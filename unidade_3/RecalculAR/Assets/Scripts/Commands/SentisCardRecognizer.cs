using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.InferenceEngine;
using Vuforia;

[DisallowMultipleComponent]
public sealed class SentisCardRecognizer : MonoBehaviour, ICardRecognitionSource
{
    [SerializeField] ModelAsset modelAsset;
    public bool ModelLoaded => worker!=null;
    public bool Available => worker!=null && registered;
    public string Message { get; private set; } = "Modelo de reconhecimento indispon\u00edvel.";
    public event Action<IReadOnlyList<CardDetection>> Detections;
    public Texture2D Preview { get; private set; }
    Worker worker;
    Tensor<float> input, output;
    VuforiaBehaviour owner;
    bool registered, subscribed, cpu, paused;
    float next;
    ScreenOrientation orientation;
    int frameWidth,frameHeight,epoch,captureEpoch;
    float scale,padX,padY;
    const int Size=640;
    void OnEnable() {
        if(!modelAsset) modelAsset=Resources.Load<ModelAsset>("RecalculAR/cards");
        if(!modelAsset) return;
        try { worker=new Worker(ModelLoader.Load(modelAsset),SystemInfo.supportsComputeShaders ? BackendType.GPUCompute : BackendType.CPU); }
        catch(Exception) { try { worker=new Worker(ModelLoader.Load(modelAsset),BackendType.CPU); cpu=true; } catch(Exception e) { Message=e.Message; } }
        if(worker!=null) Message="Modelo carregado. Aguardando camera.";
    }
    void Update() {
        if(paused || worker==null) return;
        if(!owner) owner=VuforiaBehaviour.Instance;
        if(owner && !owner.CameraDevice.IsActive) {
            if(subscribed) { epoch++; ReleaseCamera(); Detections?.Invoke(Array.Empty<CardDetection>()); }
            return;
        }
        if(owner && owner.CameraDevice.IsActive && !subscribed) { owner.World.OnStateUpdated+=OnFrame; subscribed=true; }
        if(owner && owner.CameraDevice.IsActive && !registered) registered=owner.CameraDevice.SetFrameFormat(PixelFormat.RGB888,true);
        if(output==null || !output.IsReadbackRequestDone()) return;
        try {
            if(captureEpoch==epoch && orientation==Screen.orientation) Detections?.Invoke(Decode(output.DownloadToArray(),output.shape));
        } catch(Exception e) { Fail(e); }
        finally { output=null; input?.Dispose(); input=null; }
    }
    void OnFrame() {
        if(!registered || paused || worker==null || output!=null || Time.unscaledTime<next) return;
        var turn=GetComponent<CommandTurnController>();
        if(!turn || turn.EditorTest || turn.State!=CommandTurnState.Scanning) return;
        next=Time.unscaledTime+.2f;
        try {
            var image=owner.CameraDevice.GetCameraImage(PixelFormat.RGB888);
            if(image==null || image.Pixels==null || image.Width<1 || image.Height<1) return;
            orientation=Screen.orientation; captureEpoch=epoch;
            int w=image.Width,h=image.Height;
            // Android camera buffers are landscape-native. Keep the visible preview and model in exactly the same orientation.
            int turns=orientation==ScreenOrientation.Portrait ? 1 : orientation==ScreenOrientation.PortraitUpsideDown ? 3 : orientation==ScreenOrientation.LandscapeRight ? 2 : 0;
            frameWidth=turns%2==0?w:h; frameHeight=turns%2==0?h:w;
            var pixels=new Color32[frameWidth*frameHeight]; var bytes=image.Pixels;
            int stride=image.Stride;
            for(int y=0;y<h;y++) for(int x=0;x<w;x++) {
                int i=y*stride+x*3;
                int px=x,py=y;
                if(turns==1) { px=h-1-y; py=x; }
                else if(turns==2) { px=w-1-x; py=h-1-y; }
                else if(turns==3) { px=y; py=w-1-x; }
                pixels[(frameHeight-1-py)*frameWidth+px]=new Color32(bytes[i],bytes[i+1],bytes[i+2],255);
            }
            if(!Preview || Preview.width!=frameWidth || Preview.height!=frameHeight) {
                if(Preview) Destroy(Preview); Preview=new Texture2D(frameWidth,frameHeight,TextureFormat.RGBA32,false);
            }
            Preview.SetPixels32(pixels); Preview.Apply(false);
            var values=CardImagePreprocessor.Prepare(pixels,frameWidth,frameHeight,out scale,out padX,out padY);
            input=new Tensor<float>(new TensorShape(1,3,Size,Size),values);
            worker.Schedule(input); output=worker.PeekOutput() as Tensor<float>;
            if(output==null) throw new InvalidOperationException("Expected float YOLO output.");
            output.ReadbackRequest(); Message="Lendo cartas\u2026";
        } catch(Exception e) { Fail(e); }
    }
    List<CardDetection> Decode(float[] a,TensorShape shape) {
        if(shape.rank!=3 || shape[0]!=1 || shape[1]!=8) throw new InvalidOperationException("Modelo incompat\u00edvel: esperado [1,8,N], quatro classes.");
        var result=new List<CardDetection>(); int n=shape[2];
        for(int i=0;i<n;i++) {
            int cls=0; float score=a[4*n+i];
            for(int c=1;c<4;c++) if(a[(4+c)*n+i]>score) { score=a[(4+c)*n+i]; cls=c; }
            if(score<.25f || float.IsNaN(score)) continue;
            float cx=a[i],cy=a[n+i],w=a[2*n+i],h=a[3*n+i];
            var rect=new Rect((cx-w*.5f-padX)/scale/frameWidth,1-(cy+h*.5f-padY)/scale/frameHeight,w/scale/frameWidth,h/scale/frameHeight);
            result.Add(new CardDetection((CardDirection)cls,score,rect));
        }
        return result;
    }
    void Fail(Exception e) {
        Detections?.Invoke(Array.Empty<CardDetection>()); Message="Falha no reconhecimento: "+e.Message;
        output=null; input?.Dispose(); input=null; worker?.Dispose(); worker=null;
        if(!cpu && modelAsset) { cpu=true; try { worker=new Worker(ModelLoader.Load(modelAsset),BackendType.CPU); } catch(Exception failure) { Message=failure.Message; } }
        Debug.LogWarning(Message,this);
    }
    void OnApplicationPause(bool value) {
        paused=value; epoch++; Detections?.Invoke(Array.Empty<CardDetection>());
        if(value) ReleaseCamera();
    }
    void ReleaseCamera() {
        if(owner && subscribed) owner.World.OnStateUpdated-=OnFrame;
        if(owner && registered && owner.CameraDevice.IsActive) owner.CameraDevice.SetFrameFormat(PixelFormat.RGB888,false);
        registered=false; subscribed=false;
    }
    void OnDisable() {
        ReleaseCamera(); output=null; worker?.Dispose(); worker=null; input?.Dispose(); input=null;
        if(Preview) Destroy(Preview); Preview=null;
        Detections?.Invoke(Array.Empty<CardDetection>());
    }
}
