using UnityEngine;
using Vuforia;

[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(BoardGrid))]
public sealed class BoardMovementRules : MonoBehaviour
{
    [SerializeField] private ObserverBehaviour tabuleiro;
    [SerializeField] private ObserverBehaviour[] personagens;
    [SerializeField] private BoxCollider[] colisores;
    [SerializeField] private GameObject painelAviso;
    [SerializeField] private TMPro.TextMeshProUGUI textoAviso;
    [SerializeField] private float segundosParaConfirmar=.25f;
    [SerializeField] private float toleranciaCentro=.38f;
    [SerializeField] private float toleranciaAltura=.045f;
    BoardGrid grid;
    Vector2Int[] accepted, current;
    bool[] started, valid;
    float[] since;
    public int PlayerCount => personagens.Length;
    public bool BoardTracked => tabuleiro && (tabuleiro.TargetStatus.Status==Status.TRACKED || tabuleiro.TargetStatus.Status==Status.EXTENDED_TRACKED);
    void Awake() {
        grid=GetComponent<BoardGrid>(); int n=PlayerCount;
        accepted=new Vector2Int[n]; current=new Vector2Int[n]; started=new bool[n]; valid=new bool[n]; since=new float[n];
    }
    void Update() {
        for(int i=0;i<PlayerCount;i++) {
            bool ok=TryPose(i,out var cell);
            if(!ok || !valid[i] || cell!=current[i]) since[i]=Time.unscaledTime;
            current[i]=cell; valid[i]=ok;
            if(!started[i] && Stable(i) && grid.IsCorner(cell)) { accepted[i]=cell; started[i]=true; }
        }
        if(painelAviso) painelAviso.SetActive(false);
    }
    bool TryPose(int i,out Vector2Int cell) {
        cell=default;
        if(!BoardTracked || !personagens[i] || personagens[i].TargetStatus.Status!=Status.TRACKED || !colisores[i]) return false;
        var box=colisores[i]; var world=box.transform.TransformPoint(box.center);
        if(!grid.TryGetTile(world,out cell) || !grid.NearCenter(world,cell,toleranciaCentro) || grid.IsBlocked(cell)) return false;
        float bottom=float.PositiveInfinity;
        for(int x=-1;x<=1;x+=2) for(int y=-1;y<=1;y+=2) for(int z=-1;z<=1;z+=2)
            bottom=Mathf.Min(bottom,transform.InverseTransformPoint(box.transform.TransformPoint(box.center+Vector3.Scale(box.size*.5f,new Vector3(x,y,z)))).y);
        return Mathf.Abs(bottom)<=toleranciaAltura;
    }
    public bool Stable(int i) => enabled && valid[i] && Time.unscaledTime-since[i]>=segundosParaConfirmar && TryPose(i,out var cell) && cell==current[i];
    public bool AtAccepted(int i) => started[i] && Stable(i) && current[i]==accepted[i];
    public Vector2Int Accepted(int i) => accepted[i];
    public Vector2Int Current(int i) => current[i];
    public ObserverBehaviour Player(int i) => personagens[i];
    public void Commit(int i,Vector2Int cell) { if(!Stable(i) || current[i]!=cell) throw new System.InvalidOperationException("Placement is not stable."); accepted[i]=cell; }
    public bool CanCollect(ObserverBehaviour player) {
        var turn=GetComponent<CommandTurnController>(); return enabled && turn && turn.AllowsCollection(player);
    }
    public bool IsPlayerTile(Vector2Int tile) {
        if(started==null) return false;
        for(int i=0;i<PlayerCount;i++) if((started[i] && accepted[i]==tile) || (valid[i] && current[i]==tile)) return true;
        return false;
    }
    void OnDisable() { if(painelAviso) painelAviso.SetActive(false); }
}
