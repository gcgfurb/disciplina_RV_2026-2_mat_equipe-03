using UnityEngine;
using UnityEngine.SceneManagement;
using Vuforia;

[DisallowMultipleComponent]
[RequireComponent(typeof(Collider), typeof(Rigidbody))]
public sealed class CoinRoundController : MonoBehaviour
{
    [SerializeField] private ObserverBehaviour tabuleiro;
    [SerializeField] private ObserverBehaviour[] personagens;
    [SerializeField] private Collider[] colisoresPersonagens;
    [SerializeField] private GameObject painelConclusao;
    [SerializeField] private UnityEngine.UI.Button botaoReiniciar;
    [SerializeField] private MonoBehaviour[] sistemasDaRodada;

    [SerializeField] private BoardMovementRules regrasMovimento;
    private static bool aguardarSaidaAoReiniciar;
    private Collider colisorMoeda;
    private Renderer visualMoeda;
    private bool aguardandoSaida;
    public bool RodadaConcluida { get; private set; }

    private void Awake()
    {
        colisorMoeda = GetComponent<Collider>();
        visualMoeda = GetComponent<Renderer>();
        aguardandoSaida = aguardarSaidaAoReiniciar;
        aguardarSaidaAoReiniciar = false;
        RodadaConcluida = false;
        painelConclusao.SetActive(false);
        botaoReiniciar.onClick.AddListener(Reiniciar);
    }

    private void OnDestroy()
    {
        if (botaoReiniciar) botaoReiniciar.onClick.RemoveListener(Reiniciar);
    }

    private bool TabuleiroRastreado()
    {
        return tabuleiro && (tabuleiro.TargetStatus.Status == Status.TRACKED ||
            tabuleiro.TargetStatus.Status == Status.EXTENDED_TRACKED);
    }

    private bool PersonagemRastreado(int indice)
    {
        // Physical pieces move: extended tracking can retain an obsolete pose.
        return personagens[indice] && personagens[indice].TargetStatus.Status == Status.TRACKED;
    }

    private bool Tocando(Collider outro)
    {
        return outro && outro.gameObject.activeInHierarchy &&
            Physics.ComputePenetration(colisorMoeda, transform.position, transform.rotation,
                outro, outro.transform.position, outro.transform.rotation, out _, out _);
    }

    private void LateUpdate()
    {
        bool tabuleiroVisivel = TabuleiroRastreado();
        bool visivel = tabuleiroVisivel && !RodadaConcluida;
        visualMoeda.enabled = visivel;
        colisorMoeda.enabled = visivel;
        bool algumRastreado = false;
        bool algumContato = false;
        for (int i = 0; i < personagens.Length; i++)
        {
            bool rastreado = PersonagemRastreado(i);
            colisoresPersonagens[i].enabled = rastreado && !RodadaConcluida;
            if (!rastreado || !tabuleiroVisivel) continue;
            algumRastreado = true;
            if (Tocando(colisoresPersonagens[i]) && regrasMovimento && regrasMovimento.CanCollect(personagens[i])) algumContato = true;
        }
        if (RodadaConcluida) return;
        if (aguardandoSaida)
        {
            if (algumRastreado && !algumContato) aguardandoSaida = false;
            return;
        }
        // Check the latest AR poses as well as physics callbacks; Vuforia moves Transforms.
        if (algumContato) ConcluirRodada();
    }

    private void OnTriggerEnter(Collider outro) { TentarColetar(outro); }
    private void OnTriggerStay(Collider outro) { TentarColetar(outro); }

    private void TentarColetar(Collider outro)
    {
        if (RodadaConcluida || aguardandoSaida || !TabuleiroRastreado()) return;
        for (int i = 0; i < personagens.Length; i++)
            if (outro == colisoresPersonagens[i] && PersonagemRastreado(i) && Tocando(outro) &&
                regrasMovimento && regrasMovimento.CanCollect(personagens[i]))
            {
                ConcluirRodada();
                return;
            }
    }

    public void CompleteValidated(ObserverBehaviour player)
    {
        if (!RodadaConcluida && !aguardandoSaida && TabuleiroRastreado() && regrasMovimento && regrasMovimento.CanCollect(player))
            ConcluirRodada();
    }

    private void ConcluirRodada()
    {
        if (RodadaConcluida) return;
        RodadaConcluida = true;
        var turn = tabuleiro.GetComponent<CommandTurnController>();
        if (turn) turn.CompleteRound();
        visualMoeda.enabled = false;
        colisorMoeda.enabled = false;
        foreach (var colisor in colisoresPersonagens) colisor.enabled = false;
        foreach (var sistema in sistemasDaRodada) if (sistema) sistema.enabled = false;
        painelConclusao.SetActive(true);
    }

    public void Reiniciar()
    {
        if (!RodadaConcluida) return;
        aguardarSaidaAoReiniciar = true;
        SceneManager.LoadScene(gameObject.scene.path);
    }
}