using System;
using System.Collections.Generic;
using UnityEngine;
using Vuforia;

public enum CommandTurnState { Preparing, Scanning, AwaitingPlacement, Result, RoundComplete }
[DisallowMultipleComponent]
[RequireComponent(typeof(BoardMovementRules),typeof(BoardGrid))]
[DefaultExecutionOrder(50)]
public sealed class CommandTurnController : MonoBehaviour
{
    public CommandTurnState State { get; private set; }
    public bool Locked => State == CommandTurnState.AwaitingPlacement || recovering;
    public int Selected { get; private set; }
    public bool RevealTarget { get; private set; }
    public Vector2Int Target { get; private set; }
    public string Message { get; private set; } = "Coloque o personagem em um canto do tabuleiro.";
    [SerializeField, Range(.25f,1f)] float detectionConfidence=.75f;
    [SerializeField, Range(.1f,.9f)] float suppressionIoU=.45f;
    [SerializeField, Min(1)] int consistentResults=3;
    [SerializeField, Min(.2f)] float staleSeconds=.8f;
    public readonly CardSequenceReader Reader = new CardSequenceReader();
    BoardMovementRules movement;
    BoardGrid grid;
    SentisCardRecognizer source;
    Vector2Int start;
    bool recovering, goalAuthorized;
    int goalPlayer = -1;
    public bool EditorTest { get; private set; }
    readonly List<CardDirection> testCards = new List<CardDirection>();
    float nextTest;
#if UNITY_EDITOR
    readonly EditorCardRecognitionSource editorSource = new EditorCardRecognitionSource();
#endif
    public bool CanRun => State == CommandTurnState.Scanning && Reader.Ready(Time.unscaledTime) &&
        movement.AtAccepted(Selected) && (EditorTest || source.Available);
    public bool CanCheck => State == CommandTurnState.AwaitingPlacement && !recovering && movement.Stable(Selected);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Subscribe() {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= SceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += SceneLoaded;
    }
    static void SceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode) { Bootstrap(); }
    static void Bootstrap() {
        foreach (var board in FindObjectsByType<BoardMovementRules>(FindObjectsSortMode.None))
            if (!board.GetComponent<CommandTurnController>()) board.gameObject.AddComponent<CommandTurnController>();
    }
    [Serializable] sealed class CardCalibration { public float confidence; }
    void Awake() {
        Reader.ConfidenceThreshold=detectionConfidence; Reader.SuppressionIoU=suppressionIoU;
        Reader.RequiredResults=consistentResults; Reader.StaleSeconds=staleSeconds;
        movement=GetComponent<BoardMovementRules>(); grid=GetComponent<BoardGrid>();
        var calibration=Resources.Load<TextAsset>("RecalculAR/cards-calibration");
        if(calibration) {
            var config=JsonUtility.FromJson<CardCalibration>(calibration.text);
            if(config.confidence>=.25f && config.confidence<=1f) Reader.ConfidenceThreshold=config.confidence;
        }
        source=GetComponent<SentisCardRecognizer>();
        if(!source) source=gameObject.AddComponent<SentisCardRecognizer>();
        source.Detections += OnDetections;
#if UNITY_EDITOR
        editorSource.Detections += OnEditorDetections;
#endif
        if(!GetComponent<CommandTurnUI>()) gameObject.AddComponent<CommandTurnUI>();
    }
#if UNITY_EDITOR
    void OnEditorDetections(IReadOnlyList<CardDetection> cards) {
        if(EditorTest && State==CommandTurnState.Scanning) Reader.Submit(cards,Time.unscaledTime);
    }
#endif
    void OnDetections(IReadOnlyList<CardDetection> cards) {
        if (!EditorTest && State==CommandTurnState.Scanning) Reader.Submit(cards,Time.unscaledTime);
    }
    void Update() {
        if (State==CommandTurnState.RoundComplete) return;
        if (recovering) {
            if (movement.AtAccepted(Selected)) { recovering=false; BeginScan(); }
            return;
        }
        if (State==CommandTurnState.Preparing && movement.AtAccepted(Selected)) BeginScan();
#if UNITY_EDITOR
        if (EditorTest && State==CommandTurnState.Scanning && Time.unscaledTime>=nextTest) {
            nextTest=Time.unscaledTime+.2f;
            editorSource.Publish(testCards);
        }
#endif
    }
    void BeginScan() { State=CommandTurnState.Scanning; Reader.Clear(); RevealTarget=false; goalAuthorized=false; Message="Organize 1\u20133 cartas e confirme a sequ\u00eancia."; }
    public void Select(int index) {
        if (Locked || State==CommandTurnState.RoundComplete || index<0 || index>=movement.PlayerCount) return;
        Selected=index; Reader.Clear(); goalAuthorized=false; RevealTarget=false; State=CommandTurnState.Preparing;
        Message="Coloque o personagem na casa aceita (ou em um canto para come\u00e7ar).";
    }
    public void Run() {
        if (!CanRun) return;
        start=movement.Accepted(Selected);
        var blocked=new HashSet<Vector2Int>();
        for (int x=0;x<grid.Columns;x++) for(int y=0;y<grid.Rows;y++) {
            var cell=new Vector2Int(x,y); if(grid.IsBlocked(cell)) blocked.Add(cell);
        }
        var result=CommandSimulator.Evaluate(start,(CardDirection[])Reader.Sequence.Clone(),grid.Columns,grid.Rows,blocked);
        if(!result.Valid) { Message=$"Comando {result.InvalidCommand+1} inv\u00e1lido: limite ou obst\u00e1culo. Troque as cartas."; return; }
        Target=result.Destination; RevealTarget=false; State=CommandTurnState.AwaitingPlacement;
        Message="Mova o personagem at\u00e9 a casa calculada e toque em Verificar.";
    }
    public void Check() {
        if(!CanCheck) return;
        RevealTarget=true;
        if(movement.Current(Selected)!=Target) { Message=$"Ainda n\u00e3o. Destino: coluna {Target.x+1}, linha {Target.y+1}. Tente novamente."; return; }
        movement.Commit(Selected,Target); State=CommandTurnState.Result;
        Message="Correto! Toque em Pr\u00f3ximo turno.";
        goalAuthorized=Target==grid.GoalTile; goalPlayer=Selected;
        if(goalAuthorized) foreach(var coin in GetComponentsInChildren<CoinRoundController>(true)) coin.CompleteValidated(movement.Player(Selected));
    }
    public void Next() { if(State==CommandTurnState.Result) BeginScan(); }
    public void Cancel() {
        if(State!=CommandTurnState.AwaitingPlacement || recovering) return;
        recovering=true; Reader.Clear(); RevealTarget=false; goalAuthorized=false;
        Message=$"Volte \u00e0 coluna {start.x+1}, linha {start.y+1} para cancelar.";
    }
    public bool AllowsCollection(ObserverBehaviour player) => goalAuthorized && goalPlayer==Selected &&
        State==CommandTurnState.Result && player==movement.Player(Selected) && movement.AtAccepted(Selected) && Target==grid.GoalTile;
    public void CompleteRound() { State=CommandTurnState.RoundComplete; goalAuthorized=false; Reader.Clear(); }
    public void EnableEditorTest(bool value) {
#if UNITY_EDITOR
        if(Locked || State==CommandTurnState.RoundComplete) return;
        EditorTest=value; testCards.Clear(); Reader.Clear();
#endif
    }
    public void AddTestCard(CardDirection direction) {
#if UNITY_EDITOR
        if(EditorTest && !Locked && testCards.Count<3) { testCards.Add(direction); Reader.Clear(); }
#endif
    }
    public void ClearTestCards() { if(!Locked) { testCards.Clear(); Reader.Clear(); } }
    void OnApplicationPause(bool paused) { Reader.Clear(); }
    void OnDestroy() { if(source) source.Detections-=OnDetections; }
}
