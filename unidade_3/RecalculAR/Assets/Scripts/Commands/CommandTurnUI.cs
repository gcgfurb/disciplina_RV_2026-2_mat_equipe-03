using System;
using System.Linq;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CommandTurnUI : MonoBehaviour
{
    CommandTurnController turn;
    BoardMovementRules movement;
    SentisCardRecognizer source;
    GameObject root, previewRoot;
    TextMeshProUGUI status;
    UnityEngine.UI.RawImage preview;
    UnityEngine.UI.Button run,check,cancel,next,sam,furbot;
    RectTransform previewRect;
    void Start() {
        turn=GetComponent<CommandTurnController>(); movement=GetComponent<BoardMovementRules>(); source=GetComponent<SentisCardRecognizer>();
        root=new GameObject("CommandCanvas",typeof(RectTransform),typeof(Canvas),typeof(UnityEngine.UI.CanvasScaler),typeof(UnityEngine.UI.GraphicRaycaster));
        var canvas=root.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=20;
        var scaler=root.GetComponent<UnityEngine.UI.CanvasScaler>(); scaler.uiScaleMode=UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1280,720); scaler.matchWidthOrHeight=.5f;
        var panel=Panel("CommandPanel",root.transform,new Vector2(0,0),new Vector2(1,.26f),new Color(.025f,.04f,.07f,.95f));
        var statusPanel=Panel("StatusPanel",root.transform,new Vector2(.02f,.76f),new Vector2(.98f,.98f),new Color(0,0,0,.65f));
        status=Text("Status",statusPanel.transform,Vector2.zero,Vector2.one,26);
        status.transform.SetAsLastSibling();
        sam=Button("Sam",panel.transform,.01f,.15f,()=>turn.Select(FindPlayer("Sam")));
        furbot=Button("Furbot",panel.transform,.16f,.30f,()=>turn.Select(FindPlayer("Furbot")));
        run=Button("Executar",panel.transform,.32f,.48f,turn.Run);
        check=Button("Verificar",panel.transform,.50f,.66f,turn.Check);
        cancel=Button("Cancelar",panel.transform,.68f,.82f,turn.Cancel);
        next=Button("Pr\u00f3ximo turno",panel.transform,.84f,.99f,turn.Next);
        previewRoot=new GameObject("CardPreview",typeof(RectTransform),typeof(UnityEngine.UI.RawImage)); previewRoot.transform.SetParent(root.transform,false);
        preview=previewRoot.GetComponent<UnityEngine.UI.RawImage>(); preview.raycastTarget=false; previewRect=previewRoot.GetComponent<RectTransform>();
        previewRect.anchorMin=previewRect.anchorMax=new Vector2(.5f,.51f); previewRect.pivot=new Vector2(.5f,.5f);
        var area=CardSequenceReader.ScanArea;
        var border=Panel("ScanArea",previewRoot.transform,area.min,area.max,new Color(0,.9f,.8f,.08f));
        var outline=border.AddComponent<UnityEngine.UI.Outline>(); outline.effectColor=Color.cyan; outline.effectDistance=new Vector2(2,2);
#if UNITY_EDITOR
        var tests=Panel("EditorCommands",root.transform,new Vector2(0,.26f),new Vector2(1,.34f),new Color(.15f,.08f,0,.95f));
        Button("Teste Editor",tests.transform,0,.19f,()=>turn.EnableEditorTest(!turn.EditorTest));
        string[] labels={"Norte","Oeste","Leste","Sul"};
        for(int i=0;i<4;i++) { var direction=(CardDirection)i; Button(labels[i],tests.transform,.2f+i*.16f,.35f+i*.16f,()=>turn.AddTestCard(direction)); }
        Button("Limpar",tests.transform,.85f,1,turn.ClearTestCards);
#endif
    }
    int FindPlayer(string name) { for(int i=0;i<movement.PlayerCount;i++) if(movement.Player(i).name.Contains(name)) return i; return 0; }
    void Update() {
        if(!root) return;
        var cardText=string.Join(" \u2192 ",turn.Reader.Sequence.Select(d=>d switch { CardDirection.North=>"Norte", CardDirection.West=>"Oeste",CardDirection.East=>"Leste",_=>"Sul" }));
        string selected=movement.Player(turn.Selected).name.Replace("Target","");
        string state=turn.State switch { CommandTurnState.Preparing=>"Prepara\u00e7\u00e3o",CommandTurnState.Scanning=>"Leitura",CommandTurnState.AwaitingPlacement=>"Posicionamento",CommandTurnState.Result=>"Resultado",_=>"Rodada conclu\u00edda" };
        status.text=$"{selected} | {state}\n{turn.Message}\n"+(turn.EditorTest?"[TESTE EDITOR] ":source.Message+" ")+cardText;
        run.interactable=turn.CanRun; check.interactable=turn.CanCheck;
        cancel.interactable=turn.Locked; next.interactable=turn.State==CommandTurnState.Result;
        sam.interactable=furbot.interactable=!turn.Locked && turn.State!=CommandTurnState.RoundComplete;
        previewRoot.SetActive(!turn.EditorTest && turn.State==CommandTurnState.Scanning && source.Preview);
        if(source.Preview) {
            preview.texture=source.Preview;
            var canvasRect=(RectTransform)root.transform;
            float maxW=canvasRect.rect.width*.85f,maxH=canvasRect.rect.height*.42f;
            float ratio=(float)source.Preview.width/source.Preview.height;
            float width=Mathf.Min(maxW,maxH*ratio); previewRect.sizeDelta=new Vector2(width,width/ratio);
        }
    }
    static GameObject Panel(string name,Transform parent,Vector2 min,Vector2 max,Color color) {
        var go=new GameObject(name,typeof(RectTransform),typeof(UnityEngine.UI.Image)); go.transform.SetParent(parent,false);
        var rt=go.GetComponent<RectTransform>(); rt.anchorMin=min; rt.anchorMax=max; rt.offsetMin=rt.offsetMax=Vector2.zero;
        var image=go.GetComponent<UnityEngine.UI.Image>(); image.color=color; image.raycastTarget=false; return go;
    }
    static TextMeshProUGUI Text(string name,Transform parent,Vector2 min,Vector2 max,int size) {
        var go=new GameObject(name,typeof(RectTransform),typeof(TextMeshProUGUI)); go.transform.SetParent(parent,false);
        var rt=go.GetComponent<RectTransform>();rt.anchorMin=min;rt.anchorMax=max;rt.offsetMin=new Vector2(8,3);rt.offsetMax=new Vector2(-8,-3);
        var text=go.GetComponent<TextMeshProUGUI>();text.fontSize=size;text.color=Color.white;text.raycastTarget=false;
        text.alignment=TextAlignmentOptions.MidlineLeft; return text;
    }
    static UnityEngine.UI.Button Button(string label,Transform parent,float left,float right,UnityEngine.Events.UnityAction action) {
        var go=Panel(label,parent,new Vector2(left,.1f),new Vector2(right,.9f),new Color(.08f,.24f,.32f));
        go.GetComponent<UnityEngine.UI.Image>().raycastTarget=true;
        var button=go.AddComponent<UnityEngine.UI.Button>();button.targetGraphic=go.GetComponent<UnityEngine.UI.Image>();button.onClick.AddListener(action);
        var text=Text("Label",go.transform,Vector2.zero,Vector2.one,20);text.text=label;text.alignment=TextAlignmentOptions.Center; return button;
    }
    void OnDestroy() { if(root) Destroy(root); }
}
