using System;
using UnityEngine;
using Vuforia;

[DisallowMultipleComponent]
[RequireComponent(typeof(MultiTargetBehaviour))]
public sealed class AttachCubeObstacles : MonoBehaviour
{
    [Serializable]
    private sealed class LigacaoFace
    {
        public CubeFaceContent.Face face;
        public GameObject conteudo;
    }

    [Header("Referencias")]
    [SerializeField] private CubeFaceContent seletorDeFace;
    [Tooltip("Arraste o TapeteTarget (tabuleiro inteiro), nao o ImageTarget pequeno.")]
    [SerializeField] private ObserverBehaviour tabuleiro;

    [Header("Objetos ja configurados no CuboTarget")]
    [SerializeField]
    private LigacaoFace[] faces =
    {
        new LigacaoFace { face = CubeFaceContent.Face.Back },
        new LigacaoFace { face = CubeFaceContent.Face.Front },
        new LigacaoFace { face = CubeFaceContent.Face.Left },
        new LigacaoFace { face = CubeFaceContent.Face.Right },
        new LigacaoFace { face = CubeFaceContent.Face.Top },
        new LigacaoFace { face = CubeFaceContent.Face.Bottom }
    };

    [Header("Posicionamento no tabuleiro")]
    [Tooltip("Projeta a origem do obstaculo sobre o plano do TapeteTarget.")]
    [SerializeField] private bool apoiarNoPlanoDoTabuleiro = true;
    [Tooltip("Deslocamento na direcao normal do TapeteTarget, em metros.")]
    [SerializeField] private float alturaSobreTabuleiro = 0f;

    [Header("Estabilidade")]
    [Tooltip("Evita fixar um obstaculo por perda muito breve do rastreamento.")]
    [SerializeField, Min(0f)] private float confirmarPerdaAposSegundos = 0.4f;

    [SerializeField] private BoardGrid grade;
    private Vector3 escalaOriginalCopia;
    private Vector2Int casaPendente;
    private Renderer[] renderizadoresOcultos;
    private bool[] visibilidadeOriginal;
    private GameObject modeloOculto;
    private MultiTargetBehaviour cubo;
    private Transform grupoObstaculos;
    private GameObject copiaPendente;
    private GameObject modeloPendente;
    private bool perdaPendente;
    private float instanteDaPerda;
    private int numeroDeObstaculos;

    private void Awake()
    {
        cubo = GetComponent<MultiTargetBehaviour>();
        if (!seletorDeFace) seletorDeFace = GetComponent<CubeFaceContent>();

        if (!tabuleiro || !seletorDeFace)
        {
            Debug.LogError("FixarObstaculosCubo: associe TapeteTarget e CubeFaceContent no Inspector.", this);
            enabled = false;
            return;
        }

        Transform grupoExistente = tabuleiro.transform.Find("ObstaculosFixos");
        if (grupoExistente)
        {
            grupoObstaculos = grupoExistente;
        }
        else
        {
            GameObject grupo = new GameObject("ObstaculosFixos");
            grupo.transform.SetParent(tabuleiro.transform, false);
            grupoObstaculos = grupo.transform;
        }
    }

    private void LateUpdate()
    {
        var turn = tabuleiro ? tabuleiro.GetComponent<CommandTurnController>() : null;
        if (turn && (turn.Locked || turn.State == CommandTurnState.RoundComplete)) { LimparCopiaPendente(); return; }
        if (!grade) grade = tabuleiro.GetComponent<BoardGrid>();
        bool boardTracked = tabuleiro.TargetStatus.Status == Status.TRACKED ||
            tabuleiro.TargetStatus.Status == Status.EXTENDED_TRACKED;
        if (!boardTracked) { LimparCopiaPendente(); return; }
        bool cubeTracked = cubo.TargetStatus.Status == Status.TRACKED;
        if (cubeTracked)
        {
            perdaPendente = false;
            var face = seletorDeFace.CurrentFace;
            if (!face.HasValue) { LimparCopiaPendente(); return; }
            var modelo = EncontrarConteudo(face.Value);
            if (!modelo || !modelo.activeInHierarchy) { LimparCopiaPendente(); return; }
            if (grade && (!grade.TryGetTile(cubo.transform.position, out casaPendente) ||
                !grade.CanPlaceObstacle(casaPendente)))
            {
                LimparCopiaPendente();
                return;
            }
            if (!copiaPendente || modeloPendente != modelo)
            {
                LimparCopiaPendente();
                copiaPendente = Instantiate(modelo, grupoObstaculos, true);
                copiaPendente.name = "Obstaculo_Pendente";
                escalaOriginalCopia = copiaPendente.transform.localScale;
                modeloPendente = modelo;
                foreach (var renderer in copiaPendente.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = true;
                foreach (var col in copiaPendente.GetComponentsInChildren<Collider>(true))
                    col.enabled = false;
            }
            if (grade)
            {
                AjustarCopiaNaGrade(modelo);
                OcultarOriginal(modelo);
                copiaPendente.SetActive(true);
            }
            else
            {
                copiaPendente.SetActive(false);
                copiaPendente.transform.SetPositionAndRotation(modelo.transform.position, modelo.transform.rotation);
                if (apoiarNoPlanoDoTabuleiro)
                {
                    var local = grupoObstaculos.InverseTransformPoint(modelo.transform.position);
                    local.y = alturaSobreTabuleiro;
                    copiaPendente.transform.localPosition = local;
                }
            }
            return;
        }
        RestaurarOriginal();
        if (copiaPendente && !perdaPendente)
        {
            perdaPendente = true;
            instanteDaPerda = Time.unscaledTime;
        }
        if (!perdaPendente || !copiaPendente ||
            Time.unscaledTime - instanteDaPerda < confirmarPerdaAposSegundos) return;
        if (grade && !grade.CanPlaceObstacle(casaPendente)) { LimparCopiaPendente(); return; }
        numeroDeObstaculos++;
        copiaPendente.name = "Obstaculo_" + modeloPendente.name + "_" + numeroDeObstaculos;
        copiaPendente.SetActive(true);
        var collider = copiaPendente.GetComponent<BoxCollider>();
        if (!collider) collider = copiaPendente.AddComponent<BoxCollider>();
        var bounds = LimitesLocais(copiaPendente.transform);
        collider.center = bounds.center;
        collider.size = bounds.size;
        collider.isTrigger = false;
        collider.enabled = true;
        copiaPendente = null;
        modeloPendente = null;
        perdaPendente = false;
    }

    private GameObject EncontrarConteudo(CubeFaceContent.Face face)
    {
        if (faces == null) return null;

        foreach (LigacaoFace entrada in faces)
        {
            if (entrada != null && entrada.face == face)
                return entrada.conteudo;
        }
        return null;
    }

    private void LimparCopiaPendente()
    {
        RestaurarOriginal();
        if (copiaPendente) copiaPendente.SetActive(false);
        if (copiaPendente) Destroy(copiaPendente);
        copiaPendente = null;
        modeloPendente = null;
        perdaPendente = false;
    }


    private void OnDisable() { LimparCopiaPendente(); }


    private void RestaurarOriginal()
    {
        if (renderizadoresOcultos != null)
            for (int i = 0; i < renderizadoresOcultos.Length; i++)
                if (renderizadoresOcultos[i]) renderizadoresOcultos[i].enabled = visibilidadeOriginal[i];
        renderizadoresOcultos = null;
        visibilidadeOriginal = null;
        modeloOculto = null;
    }


    private void OcultarOriginal(GameObject modelo)
    {
        if (modeloOculto != modelo)
        {
            RestaurarOriginal();
            modeloOculto = modelo;
            renderizadoresOcultos = modelo.GetComponentsInChildren<Renderer>(true);
            visibilidadeOriginal = new bool[renderizadoresOcultos.Length];
            for (int i = 0; i < renderizadoresOcultos.Length; i++)
                visibilidadeOriginal[i] = renderizadoresOcultos[i].enabled;
        }
        foreach (var renderer in renderizadoresOcultos) if (renderer) renderer.enabled = false;
    }


    private void AjustarCopiaNaGrade(GameObject modelo)
    {
        var t = copiaPendente.transform;
        t.localScale = escalaOriginalCopia;
        Vector3 forward = Vector3.ProjectOnPlane(modelo.transform.forward, grade.transform.up);
        if (forward.sqrMagnitude < 0.001f) forward = grade.transform.forward;
        grade.SnapObstacle(t, casaPendente, Quaternion.LookRotation(forward, grade.transform.up), alturaSobreTabuleiro);
    }


    private Bounds LimitesLocais(Transform root)
    {
        var bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool first = true;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            var world = renderer.localBounds;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        var p = root.InverseTransformPoint(renderer.transform.TransformPoint(world.center +
                            Vector3.Scale(world.extents, new Vector3(x, y, z))));
                        if (first) { bounds = new Bounds(p, Vector3.zero); first = false; }
                        else bounds.Encapsulate(p);
                    }
        }
        if (first) bounds = new Bounds(Vector3.zero, Vector3.one * 0.05f);
        return bounds;
    }
}