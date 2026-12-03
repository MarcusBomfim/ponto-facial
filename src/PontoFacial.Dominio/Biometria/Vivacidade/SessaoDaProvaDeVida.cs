using PontoFacial.Dominio.Comum;

namespace PontoFacial.Dominio.Biometria.Vivacidade;

/// <summary>
/// Uma tentativa de prova de vida, quadro a quadro: do rosto de frente,
/// pelos movimentos sorteados, de volta à frente.
/// </summary>
/// <remarks>
/// <para>
/// Cada movimento tem três tempos: ir para o lado pedido, ficar virado o
/// bastante para o relevo aparecer, voltar para a frente. O relevo de cada
/// movimento é a mediana dos quadros em que o rosto estava virado; o da
/// prova, o menor entre os movimentos — quem tenta com uma foto tem de
/// enganar todos.
/// </para>
/// <para>
/// O acompanhamento só garante que é o mesmo rosto se os quadros vierem
/// seguidos e se nenhum ponto se perder. Quando o acompanhamento se perde —
/// quem vira rápido ou longe demais — ou a câmera deixa um buraco entre dois
/// quadros, a sessão não recusa de uma vez: ela retoma (ADR-0023). O
/// movimento em curso é descartado, a tela pede o rosto de frente, e a
/// sessão recomeça desse movimento com um quadro de referência novo, desde
/// que o rosto seja o mesmo do começo, pelo vetor. São até
/// <see cref="RetomadasMaximas"/> por prova; depois, a recusa.
/// </para>
/// <para>
/// A sessão recusa sem esperar o fim quando o tempo acaba, quando o rosto vai
/// para outro lado antes do pedido, quando outro rosto aparece na retomada e
/// quando as retomadas acabam. O relevo é julgado no fim, contra o
/// <see cref="CriterioDaProvaDeVida"/>.
/// </para>
/// </remarks>
public sealed class SessaoDaProvaDeVida
{
    /// <summary>O giro que conta como virar para o lado, em distâncias entre os olhos.</summary>
    public const double GiroMinimo = 0.12;

    /// <summary>A inclinação que conta como olhar para cima ou para baixo, em frações da distância dos olhos à boca.</summary>
    public const double InclinacaoMinima = 0.07;

    /// <summary>O quanto o plano do rosto tem de se inclinar para o relevo ser medido.</summary>
    public const double EncurtamentoMinimo = 0.2;

    /// <summary>O maior desvio do nariz no quadro de referência para ele contar como de frente.</summary>
    public const double GiroDeFrente = 0.1;

    /// <summary>
    /// O giro a partir do qual a tela avisa que não precisa virar tanto: uns
    /// 35° numa cabeça, 2,5 vezes o mínimo. Perto do perfil, o olho do lado
    /// de lá some atrás do nariz, e o acompanhamento se perde.
    /// </summary>
    public const double GiroDemais = 0.3;

    /// <summary>
    /// A inclinação a partir da qual a tela avisa que não precisa virar
    /// tanto: também uns 35° numa cabeça, mas 4 vezes o mínimo — a medida da
    /// inclinação cresce mais depressa com o ângulo que a do giro.
    /// </summary>
    public const double InclinacaoDemais = 0.28;

    /// <summary>Quantas vezes a prova retoma depois de o acompanhamento se perder ou de a câmera travar.</summary>
    public const int RetomadasMaximas = 2;

    /// <summary>
    /// Quanto tempo o rosto fica virado antes de a tela mandar voltar: com
    /// vários quadros no auge, o relevo é a mediana deles, e não um quadro só.
    /// </summary>
    public static readonly TimeSpan TempoNoAuge = TimeSpan.FromMilliseconds(300);

    public static readonly TimeSpan TempoPorMovimento = TimeSpan.FromSeconds(6);

    public static readonly TimeSpan TempoParaTerminar = TimeSpan.FromSeconds(4);

    /// <summary>Quanto tempo a retomada espera o rosto de frente.</summary>
    public static readonly TimeSpan TempoParaRetomar = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan IntervaloMaximoEntreQuadros = TimeSpan.FromMilliseconds(250);

    private static readonly Movimento[] TodosOsMovimentos = [Movimento.Esquerda, Movimento.Direita, Movimento.Cima, Movimento.Baixo];

    private readonly CriterioDaProvaDeVida _criterio;

    private readonly LimiarDeAceitacao _mesmaPessoa;

    private readonly ModeloFacial _modeloInicial;

    private readonly DateTimeOffset _inicio;

    private readonly List<MovimentoFeito> _feitos = [];

    private readonly List<double> _relevos = [];

    private PontosDoRosto _referencia;

    private DateTimeOffset _ultimo;

    private DateTimeOffset _inicioDoPasso;

    private int _indice;

    private DateTimeOffset? _noAugeDesde;

    private Fase _fase = Fase.Indo;

    private int _retomadas;

    private MotivoDaRecusa _motivoDaRetomada;

    private SessaoDaProvaDeVida(Desafio desafio, CriterioDaProvaDeVida criterio, LimiarDeAceitacao mesmaPessoa, PontosDoRosto referencia, ModeloFacial modeloInicial, DateTimeOffset inicio)
    {
        Desafio = desafio;
        _criterio = criterio;
        _mesmaPessoa = mesmaPessoa;
        _referencia = referencia;
        _modeloInicial = modeloInicial;
        _inicio = inicio;
        _ultimo = inicio;
        _inicioDoPasso = inicio;
    }

    private enum Fase
    {
        Indo,
        Voltando,
        Terminando,
        Retomando,
    }

    public Desafio Desafio { get; }

    /// <summary>O movimento que a pessoa deve fazer agora; nada quando é para voltar à frente ou quando terminou.</summary>
    public Movimento? MovimentoPedido => !Terminou && _fase == Fase.Indo ? Desafio.Movimentos[_indice] : null;

    /// <summary>O que mostrar na tela agora; nada quando terminou.</summary>
    public string? Instrucao => Terminou ? null : _fase switch
    {
        Fase.Indo when _noAugeDesde is not null => Instrucoes.SegureAssim,
        Fase.Indo => Instrucoes.Do(Desafio.Movimentos[_indice]),
        Fase.Voltando or Fase.Retomando => Instrucoes.VolteParaAFrente,
        _ => Instrucoes.OlheParaACamera,
    };

    /// <summary>
    /// O que a tela avisa além da instrução: que virou demais, ou por que a
    /// prova está retomando. Nada quando não há o que avisar.
    /// </summary>
    public string? Aviso { get; private set; }

    /// <summary>A sessão espera um quadro com o vetor do rosto: o de frente, do fim, ou o da retomada.</summary>
    public bool PedeModelo => !Terminou && _fase is Fase.Terminando or Fase.Retomando;

    /// <summary>
    /// A sessão está retomando: o próximo quadro que serve é o rosto de
    /// frente achado pelo detector, com o vetor, e não os pontos
    /// acompanhados, que se perderam.
    /// </summary>
    public bool Retomando => !Terminou && _fase == Fase.Retomando;

    /// <summary>Quantas vezes a prova retomou até aqui.</summary>
    public int Retomadas => _retomadas;

    public ProvaDeVida? Resultado { get; private set; }

    public bool Terminou => Resultado is not null;

    /// <summary>
    /// O nariz no meio dos olhos, com a folga de <see cref="GiroDeFrente"/>:
    /// o rosto serve de referência.
    /// </summary>
    public static bool EstaDeFrente(PontosDoRosto pontos)
    {
        ArgumentNullException.ThrowIfNull(pontos);

        return Math.Abs(MedidaDoQuadro.Pose(pontos).Lado) <= GiroDeFrente;
    }

    /// <summary>
    /// Começa pelo quadro de referência: o rosto de frente, com o vetor dele,
    /// que é o que a conferência compara com o cadastro.
    /// </summary>
    /// <param name="mesmaPessoa">O limiar com que a retomada confere que o rosto de frente é o do começo.</param>
    public static SessaoDaProvaDeVida Iniciar(Desafio desafio, CriterioDaProvaDeVida criterio, LimiarDeAceitacao mesmaPessoa, QuadroDaCamera referencia)
    {
        ArgumentNullException.ThrowIfNull(desafio);
        ArgumentNullException.ThrowIfNull(criterio);
        ArgumentNullException.ThrowIfNull(mesmaPessoa);
        ArgumentNullException.ThrowIfNull(referencia);

        if (referencia.Pontos is null)
        {
            throw new ExcecaoDeDominio("A prova de vida começa com o rosto na imagem.");
        }

        if (referencia.Modelo is null)
        {
            throw new ExcecaoDeDominio("A prova de vida começa com o vetor do rosto de frente: é ele que diz de quem é a prova.");
        }

        if (referencia.Modelo.Reconhecedor != mesmaPessoa.Reconhecedor)
        {
            throw new ExcecaoDeDominio(
                $"O limiar da retomada é do reconhecedor {mesmaPessoa.Reconhecedor}, e o vetor do rosto, do {referencia.Modelo.Reconhecedor}.");
        }

        if (!EstaDeFrente(referencia.Pontos))
        {
            throw new ExcecaoDeDominio("A prova de vida começa com o rosto de frente para a câmera.");
        }

        return new SessaoDaProvaDeVida(desafio, criterio, mesmaPessoa, referencia.Pontos, referencia.Modelo, referencia.Em);
    }

    public void Registrar(QuadroDaCamera quadro)
    {
        ArgumentNullException.ThrowIfNull(quadro);

        if (Terminou)
        {
            throw new InvalidOperationException("A prova de vida já terminou.");
        }

        if (quadro.Em <= _ultimo)
        {
            throw new ArgumentException("Os quadros chegam em ordem: este não é posterior ao anterior.", nameof(quadro));
        }

        var intervalo = quadro.Em - _ultimo;
        _ultimo = quadro.Em;

        if (_fase == Fase.Retomando)
        {
            Retomar(quadro);
            return;
        }

        if (intervalo > IntervaloMaximoEntreQuadros)
        {
            Perder(MotivoDaRecusa.QuadrosEspacados, AvisosDaProva.CameraTravou, quadro.Em);
            return;
        }

        if (quadro.Pontos is null)
        {
            Perder(MotivoDaRecusa.RostoPerdido, AvisosDaProva.Retomando, quadro.Em);
            return;
        }

        var medida = MedidaDoQuadro.Entre(_referencia, quadro.Pontos);
        var limite = _fase == Fase.Terminando ? TempoParaTerminar : TempoPorMovimento;

        if (quadro.Em - _inicioDoPasso > limite)
        {
            Recusar(MotivoDaRecusa.TempoEsgotado);
            return;
        }

        switch (_fase)
        {
            case Fase.Indo:
                Ir(medida, quadro.Em);
                break;
            case Fase.Voltando:
                Voltar(medida, quadro.Em);
                break;
            case Fase.Terminando:
                Aviso = null;

                if (DeFrente(medida) && quadro.Modelo is not null)
                {
                    Concluir(quadro.Modelo);
                }

                break;
        }
    }

    /// <summary>Quanto do movimento foi feito: 1 é o mínimo que conta.</summary>
    internal static double Avanco(MedidaDoQuadro medida, Movimento movimento) => movimento switch
    {
        Movimento.Esquerda => medida.Giro / GiroMinimo,
        Movimento.Direita => -medida.Giro / GiroMinimo,
        Movimento.Cima => -medida.Inclinacao / InclinacaoMinima,
        Movimento.Baixo => medida.Inclinacao / InclinacaoMinima,
        _ => throw new ArgumentOutOfRangeException(nameof(movimento), movimento, "Movimento desconhecido."),
    };

    /// <summary>O rosto virou bem mais que o pedido, no sentido do pedido.</summary>
    internal static bool Demais(MedidaDoQuadro medida, Movimento movimento) => movimento switch
    {
        Movimento.Esquerda => medida.Giro >= GiroDemais,
        Movimento.Direita => -medida.Giro >= GiroDemais,
        Movimento.Cima => -medida.Inclinacao >= InclinacaoDemais,
        Movimento.Baixo => medida.Inclinacao >= InclinacaoDemais,
        _ => throw new ArgumentOutOfRangeException(nameof(movimento), movimento, "Movimento desconhecido."),
    };

    private static bool DeFrente(MedidaDoQuadro medida) =>
        Math.Abs(medida.Giro) <= GiroMinimo / 2 && Math.Abs(medida.Inclinacao) <= InclinacaoMinima / 2;

    private static bool Mede(MedidaDoQuadro medida, Movimento movimento) =>
        Avanco(medida, movimento) >= 1 && medida.Encurtamento >= EncurtamentoMinimo && !double.IsNaN(medida.Relevo);

    private void Ir(MedidaDoQuadro medida, DateTimeOffset em)
    {
        var pedido = Desafio.Movimentos[_indice];
        var avanco = Avanco(medida, pedido);
        var outro = TodosOsMovimentos.Where(movimento => movimento != pedido).Max(movimento => Avanco(medida, movimento));

        if (outro >= 1 && outro > avanco)
        {
            Recusar(MotivoDaRecusa.MovimentoTrocado);
            return;
        }

        Aviso = Demais(medida, pedido) ? AvisosDaProva.VirouDemais : null;

        if (!Mede(medida, pedido))
        {
            // Saiu do auge antes do tempo: a contagem recomeça.
            _noAugeDesde = null;
            _relevos.Clear();
            return;
        }

        _noAugeDesde ??= em;
        _relevos.Add(medida.Relevo);

        if (em - _noAugeDesde >= TempoNoAuge)
        {
            _fase = Fase.Voltando;
            _noAugeDesde = null;
        }
    }

    private void Voltar(MedidaDoQuadro medida, DateTimeOffset em)
    {
        var pedido = Desafio.Movimentos[_indice];
        Aviso = Demais(medida, pedido) ? AvisosDaProva.VirouDemais : null;

        if (Mede(medida, pedido))
        {
            _relevos.Add(medida.Relevo);
        }

        if (!DeFrente(medida))
        {
            return;
        }

        _feitos.Add(new MovimentoFeito(pedido, Mediana(_relevos), _relevos.Count, em - _inicioDoPasso));
        _relevos.Clear();
        Aviso = null;
        _indice++;
        _inicioDoPasso = em;
        _fase = _indice == Desafio.Movimentos.Count ? Fase.Terminando : Fase.Indo;
    }

    /// <summary>
    /// O acompanhamento se perdeu, ou a câmera travou: retoma, se ainda
    /// houver retomada; senão, recusa pelo motivo.
    /// </summary>
    private void Perder(MotivoDaRecusa motivo, string aviso, DateTimeOffset em)
    {
        if (_retomadas == RetomadasMaximas)
        {
            Recusar(motivo);
            return;
        }

        _retomadas++;
        _motivoDaRetomada = motivo;
        _fase = Fase.Retomando;
        _inicioDoPasso = em;
        _noAugeDesde = null;
        _relevos.Clear();
        Aviso = aviso;
    }

    /// <summary>
    /// Espera o rosto de frente, com o vetor; se for o do começo, ele é a
    /// referência nova, e o movimento em curso recomeça do zero.
    /// </summary>
    private void Retomar(QuadroDaCamera quadro)
    {
        if (quadro.Em - _inicioDoPasso > TempoParaRetomar)
        {
            Recusar(_motivoDaRetomada);
            return;
        }

        if (quadro.Pontos is null || quadro.Modelo is null || !EstaDeFrente(quadro.Pontos))
        {
            return;
        }

        if (quadro.Modelo.Reconhecedor != _modeloInicial.Reconhecedor
            || !_mesmaPessoa.Aceita(_modeloInicial.Similaridade(quadro.Modelo)))
        {
            // Outro rosto no lugar do que começou: quem fizer os movimentos daqui em diante não é quem a prova identifica.
            Recusar(MotivoDaRecusa.RostoPerdido);
            return;
        }

        _referencia = quadro.Pontos;
        _inicioDoPasso = quadro.Em;
        _fase = _indice == Desafio.Movimentos.Count ? Fase.Terminando : Fase.Indo;
        Aviso = null;
    }

    private void Concluir(ModeloFacial modeloFinal)
    {
        var menor = _feitos.Min(feito => feito.Relevo);

        Resultado = _criterio.Aceita(menor)
            ? new ProvaDeVida(Desafio, _criterio, _inicio, _ultimo, _feitos.AsReadOnly(), menor, null, _modeloInicial, modeloFinal, _retomadas)
            : new ProvaDeVida(Desafio, _criterio, _inicio, _ultimo, _feitos.AsReadOnly(), menor, MotivoDaRecusa.SemRelevo, null, null, _retomadas);
        Aviso = null;
    }

    private void Recusar(MotivoDaRecusa motivo)
    {
        Resultado = new ProvaDeVida(Desafio, _criterio, _inicio, _ultimo, _feitos.AsReadOnly(), null, motivo, null, null, _retomadas);
        Aviso = null;
    }

    private static double Mediana(List<double> valores)
    {
        var ordenados = valores.Order().ToArray();
        var meio = ordenados.Length / 2;

        return ordenados.Length % 2 == 1 ? ordenados[meio] : (ordenados[meio - 1] + ordenados[meio]) / 2;
    }
}

/// <summary>Os avisos da tela durante a prova, além da instrução.</summary>
public static class AvisosDaProva
{
    public const string VirouDemais = "Não precisa virar tanto.";

    public const string Retomando = "O rosto virou rápido ou longe demais. Volte para a frente, e a prova continua.";

    public const string CameraTravou = "A câmera travou por um instante. Volte para a frente, e a prova continua.";
}
