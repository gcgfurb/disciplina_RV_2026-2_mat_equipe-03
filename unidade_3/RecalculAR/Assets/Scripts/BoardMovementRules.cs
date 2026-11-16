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
    [SerializeField, Min(0f)] private float segundosParaConfirmar = 0.25f;
    [Tooltip("Accept physical-piece placement near a tile centre, avoiding edge jitter.")]
    [SerializeField, Range(0.1f, 0.49f)] private float toleranciaCentro = 0.38f;
    [SerializeField, Min(0f)] private float toleranciaAltura = 0.045f;
    private BoardGrid grid;
    private TileMovementState[] estados;

    private void Awake()
    {
        grid = GetComponent<BoardGrid>();
        estados = new TileMovementState[personagens.Length];
        for (int i = 0; i < estados.Length; i++) estados[i] = new TileMovementState();
    }

    private bool BoardTracked => tabuleiro &&
        (tabuleiro.TargetStatus.Status == Status.TRACKED || tabuleiro.TargetStatus.Status == Status.EXTENDED_TRACKED);

    private void UpdatePlayer(int i)
    {
        if (!BoardTracked || !personagens[i] || personagens[i].TargetStatus.Status != Status.TRACKED)
        {
            estados[i].TrackingLost();
            return;
        }
        var box = colisores[i];
        Vector3 worldCenter = box.transform.TransformPoint(box.center);
        bool inside = grid.TryGetTile(worldCenter, out var tile);
        float lowest = float.PositiveInfinity;
        // Use the physical model bounds, even when Vuforia has disabled its collider.
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 p = box.center + Vector3.Scale(box.size * 0.5f, new Vector3(x, y, z));
                    lowest = Mathf.Min(lowest, transform.InverseTransformPoint(box.transform.TransformPoint(p)).y);
                }
        estados[i].Sample(tile, inside, inside && grid.NearCenter(worldCenter, tile, toleranciaCentro),
            Mathf.Abs(lowest) <= toleranciaAltura, inside && grid.IsBlocked(tile),
            inside && grid.IsCorner(tile), Time.unscaledTime, segundosParaConfirmar);
    }

    private void LateUpdate()
    {
        for (int i = 0; i < estados.Length; i++) UpdatePlayer(i);
        string message = null;
        for (int i = 0; i < estados.Length; i++)
        {
            var state = estados[i];
            if (state.MustReturn)
            {
                message = personagens[i].name.Replace("Target", "") +
                    ": movimento inválido. Volte à casa anterior (coluna " +
                    (state.LastTile.x + 1) + ", linha " + (state.LastTile.y + 1) + ").";
                break;
            }
        }
        if (message == null)
        {
            for (int i = 0; i < estados.Length; i++)
            {
                if (!estados[i].HasStarted && personagens[i] &&
                    personagens[i].TargetStatus.Status == Status.TRACKED)
                {
                    message = personagens[i].name.Replace("Target", "") +
                        ": comece em um dos quatro cantos do tabuleiro.";
                    break;
                }
            }
        }
        if (message == null && !System.Array.Exists(estados, s => s.HasStarted))
            message = "Comece em um dos quatro cantos do tabuleiro. Mova uma casa por vez.";
        painelAviso.SetActive(message != null);
        if (message != null) textoAviso.text = message;
    }

    public bool CanCollect(ObserverBehaviour personagem)
    {
        if (!enabled || estados == null) return false;
        // Physics callbacks can happen before LateUpdate; validate the current pose again.
        for (int i = 0; i < estados.Length; i++) UpdatePlayer(i);
        for (int i = 0; i < estados.Length; i++) if (estados[i].MustReturn) return false;
        for (int i = 0; i < personagens.Length; i++)
            if (personagens[i] == personagem)
                return estados[i].HasStarted && estados[i].CanCollect && estados[i].LastTile == grid.GoalTile;
        return false;
    }

    public bool IsPlayerTile(Vector2Int tile)
    {
        if (estados == null) return false;
        for (int i = 0; i < estados.Length; i++)
        {
            if (estados[i].HasStarted && estados[i].LastTile == tile) return true;
            if (personagens[i] && personagens[i].TargetStatus.Status == Status.TRACKED &&
                grid.TryGetTile(colisores[i].transform.TransformPoint(colisores[i].center), out var current) &&
                current == tile) return true;
        }
        return false;
    }

    private void OnDisable()
    {
        if (painelAviso) painelAviso.SetActive(false);
    }
}