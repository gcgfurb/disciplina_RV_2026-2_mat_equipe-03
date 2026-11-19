using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Unity.InferenceEngine;

public static class CardModelParityValidator
{
    [Serializable] sealed class Fixture { public int index; public string input_sha256; public string output_sha256; public string image_sha256; }
    [Serializable] sealed class Manifest { public Fixture[] fixtures; }
    [Serializable] sealed class Report { public bool passed; public string fixture_manifest_sha256; public string onnx_sha256; public string details; }
    static string Hash(byte[] data) { using var h=SHA256.Create(); return string.Concat(h.ComputeHash(data).Select(b=>b.ToString("x2"))); }
    static float[] Floats(string path) { var bytes=File.ReadAllBytes(path);var a=new float[bytes.Length/4];Buffer.BlockCopy(bytes,0,a,0,bytes.Length);return a; }
    [MenuItem("RecalculAR/Validate card model parity")]
    public static void Validate()
    {
        const string asset="Assets/Editor/CardModelValidation/candidate.onnx";
        string project=Directory.GetParent(Application.dataPath).FullName;
        string root=File.ReadAllText(Path.Combine(project,"Assets/Editor/CardModelValidation/fixture-directory.txt")).Trim();
        var report=new Report { passed=false,fixture_manifest_sha256=Hash(File.ReadAllBytes(Path.Combine(root,"parity.json"))),onnx_sha256=Hash(File.ReadAllBytes(Path.Combine(project,asset))) };
        try {
            var model=ModelLoader.Load(AssetDatabase.LoadAssetAtPath<ModelAsset>(asset));
            var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"parity.json")));
            if(manifest.fixtures==null || manifest.fixtures.Length==0) throw new Exception("No parity fixtures.");
            foreach(var fixture in manifest.fixtures) {
                string stem=Path.Combine(root,fixture.index.ToString()); string path=stem+".input.f32";
                if(Hash(File.ReadAllBytes(path))!=fixture.input_sha256 || Hash(File.ReadAllBytes(stem+".output.f32"))!=fixture.output_sha256 || Hash(File.ReadAllBytes(stem+".png"))!=fixture.image_sha256) throw new Exception("Fixture checksum mismatch.");
                var input=Floats(path);var expected=Floats(stem+".output.f32");
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                try {
                    texture.LoadImage(File.ReadAllBytes(stem+".png"));
                    var prepared=CardImagePreprocessor.Prepare(texture.GetPixels32(),texture.width,texture.height,out _,out _,out _);
                    if(prepared.Length!=input.Length || prepared.Where((v,i)=>Math.Abs(v-input[i])>1.01f/255).Any()) throw new Exception("Preprocessing mismatch: "+stem);
                } finally { UnityEngine.Object.DestroyImmediate(texture); }
                var backends=SystemInfo.supportsComputeShaders ? new[]{BackendType.CPU,BackendType.GPUCompute} : new[]{BackendType.CPU};
                foreach(var backend in backends) {
                    using var worker=new Worker(model,backend);
                    using var tensor=new Tensor<float>(new TensorShape(1,3,640,640),input);
                    worker.Schedule(tensor);
                    var result=(worker.PeekOutput() as Tensor<float>).DownloadToArray();
                    if(result.Length!=expected.Length || result.Where((v,i)=>float.IsNaN(v)||float.IsInfinity(v)||Math.Abs(v-expected[i])>.001f+.001f*Math.Abs(expected[i])).Any())
                        throw new Exception("Sentis output mismatch: "+stem+" "+backend);
                }
            }
            report.passed=true;report.details="Shared runtime preprocessing and Sentis raw tensors passed on supported backends.";
        } catch(Exception e) { report.details=e.ToString();Debug.LogException(e); }
        File.WriteAllText(Path.Combine(root,"sentis.json"),JsonUtility.ToJson(report,true));
        if(!report.passed) throw new Exception("Card parity failed. See sentis.json.");
        Debug.Log("Card parity passed; explicit gated deployment can now run.");
    }
}
