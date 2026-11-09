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
        bool cuboRastreado = cubo.TargetStatus.Status == Status.TRACKED;

        if (cuboRastreado)
        {
            // Uma breve perda seguida de nova deteccao nao fixa o obstaculo.
            perdaPendente = false;

            bool tabuleiroRastreado =
                tabuleiro.TargetStatus.Status == Status.TRACKED ||
                tabuleiro.TargetStatus.Status == Status.EXTENDED_TRACKED;

            CubeFaceContent.Face? face = seletorDeFace.CurrentFace;
            if (!tabuleiroRastreado || !face.HasValue)
            {
                LimparCopiaPendente();
                return;
            }

            GameObject modelo = EncontrarConteudo(face.Value);
            if (!modelo || !modelo.activeInHierarchy)
            {
                LimparCopiaPendente();
                return;
            }

            if (!copiaPendente || modeloPendente != modelo)
            {
                LimparCopiaPendente();
                // Captura a copia enquanto o cubo ainda esta rastreado;
                // assim, o Vuforia nao desativou os renderizadores originais.
                copiaPendente = Instantiate(modelo, grupoObstaculos, true);
                copiaPendente.name = "Obstaculo_Pendente";
                copiaPendente.SetActive(false);
                modeloPendente = modelo;
            }

            // Atualiza a ultima pose valida, relativamente ao tabuleiro.
            copiaPendente.transform.SetPositionAndRotation(
                modelo.transform.position, modelo.transform.rotation);

            if (apoiarNoPlanoDoTabuleiro)
            {
                Vector3 posicaoLocal = grupoObstaculos.InverseTransformPoint(modelo.transform.position);
                posicaoLocal.y = alturaSobreTabuleiro;
                copiaPendente.transform.localPosition = posicaoLocal;
            }

            return;
        }

        // O cubo deixou de estar rastreado: aguarda para evitar perda momentanea.
        if (copiaPendente && !perdaPendente)
        {
            perdaPendente = true;
            instanteDaPerda = Time.unscaledTime;
        }

        if (perdaPendente && copiaPendente &&
            Time.unscaledTime - instanteDaPerda >= confirmarPerdaAposSegundos)
        {
            numeroDeObstaculos++;
            copiaPendente.name = "Obstaculo_" + modeloPendente.name + "_" + numeroDeObstaculos;
            copiaPendente.SetActive(true);

            // A copia agora pertence ao tabuleiro e nao sera alterada pelo cubo.
            copiaPendente = null;
            modeloPendente = null;
            perdaPendente = false;
        }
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
        if (copiaPendente) Destroy(copiaPendente);
        copiaPendente = null;
        modeloPendente = null;
        perdaPendente = false;
    }
}