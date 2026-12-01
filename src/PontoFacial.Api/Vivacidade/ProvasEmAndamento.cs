using System.Collections.Concurrent;
using System.Globalization;
using PontoFacial.Api.Configuracao;
using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Documentos;
using PontoFacial.Dominio.Registro;
using PontoFacial.Persistencia;

namespace PontoFacial.Api.Vivacidade;

/// <summary>Para que serve a prova de vida.</summary>
internal enum Finalidade
{
    /// <summary>Marcar o ponto pelo rosto: uma prova.</summary>
    Marcacao = 1,

    /// <summary>Cadastrar o rosto: duas provas (ADR-0019).</summary>
    Cadastro = 2,
}

/// <summary>Quem abriu a prova, pelo token: só ele manda os quadros e lê o resultado.</summary>
/// <param name="Empresa">A empresa do token.</param>
/// <param name="Papel">O papel do token: o trabalhador, no aparelho dele, ou o quiosque.</param>
/// <param name="Quem">O CPF do trabalhador, ou o estabelecimento e o aparelho do quiosque.</param>
internal sealed record DonoDaProva(Guid Empresa, string Papel, string Quem);

/// <summary>Um quadro como chegou: a imagem e quando a câmera o tirou, em milissegundos desde o começo da prova no aparelho.</summary>
internal sealed record QuadroRecebido(ReadOnlyMemory<byte> Imagem, long Em);

/// <summary>
/// Uma prova de vida em andamento, com os quadros que já chegaram: uma prova
/// para marcar, duas para cadastrar o rosto.
/// </summary>
/// <remarks>
/// <para>
/// O instante de cada quadro é o da abertura da sessão, no relógio do
/// servidor, mais o tempo que o aparelho mediu desde então. O acompanhamento
/// do rosto precisa dos intervalos da câmera, e não dos da rede, que chegam
/// em rajadas.
/// </para>
/// <para>
/// O aparelho não escolhe o tempo à vontade. O quadro não pode estar no
/// futuro do servidor, nem chegar mais de <see cref="AtrasoMaximo"/> depois
/// de tirado. Uma prova feita com calma fora da câmera, quadro a quadro, não
/// chega a tempo (ADR-0020).
/// </para>
/// </remarks>
internal sealed class SessaoNaCamera
{
    /// <summary>Quanto o quadro pode estar à frente do relógio do servidor: a diferença de ritmo entre os dois relógios.</summary>
    public static readonly TimeSpan AdiantamentoMaximo = TimeSpan.FromSeconds(1);

    /// <summary>Quanto tempo o quadro pode levar da câmera ao servidor.</summary>
    public static readonly TimeSpan AtrasoMaximo = TimeSpan.FromSeconds(3);

    public const string Atrasados =
        "Os quadros da câmera chegaram atrasados: a conexão está lenta demais para a prova de vida. Tente de novo ou marque pelo código pessoal.";

    public const string NoFuturo = "Os quadros da câmera não vieram em tempo real. Tente de novo ou marque pelo código pessoal.";

    private readonly IFabricaDeProvas _fabrica;

    private readonly List<ProvaDeVida> _aprovadas = [];

    private long _ultimoEm = -1;

    public SessaoNaCamera(Guid id, DonoDaProva dono, Finalidade finalidade, Cpf? trabalhador, Guid? estabelecimento, Coletor? coletor, DateTimeOffset abertaEm, IFabricaDeProvas fabrica)
    {
        Id = id;
        Dono = dono;
        Finalidade = finalidade;
        Trabalhador = trabalhador;
        Estabelecimento = estabelecimento;
        Coletor = coletor;
        AbertaEm = abertaEm;
        UltimoContato = abertaEm;
        _fabrica = fabrica;
        Atual = fabrica.Nova(Desafio.Sortear());
    }

    public Guid Id { get; }

    public DonoDaProva Dono { get; }

    public Finalidade Finalidade { get; }

    /// <summary>De quem é a prova; nada na gravação do ensaio, que não identifica ninguém (ADR-0022).</summary>
    public Cpf? Trabalhador { get; }

    /// <summary>Onde marcar, na prova de marcação.</summary>
    public Guid? Estabelecimento { get; }

    public Coletor? Coletor { get; }

    public DateTimeOffset AbertaEm { get; }

    public DateTimeOffset UltimoContato { get; private set; }

    public int ProvasPedidas => Finalidade == Finalidade.Cadastro ? CadastroFacial.ProvasDoCadastro : 1;

    /// <summary>A prova que está sendo feita agora, de 1 a <see cref="ProvasPedidas"/>.</summary>
    public int NumeroDaProva => Math.Min(_aprovadas.Count + 1, ProvasPedidas);

    public IProvaNaCamera Atual { get; private set; }

    public IReadOnlyList<ProvaDeVida> Aprovadas => _aprovadas.AsReadOnly();

    /// <summary>Todas as provas pedidas foram aprovadas: falta marcar, ou cadastrar.</summary>
    public bool Pronta => _aprovadas.Count == ProvasPedidas;

    /// <summary>A prova foi recusada: o motivo, para quem está diante da câmera.</summary>
    public string? Recusa { get; private set; }

    /// <summary>Os quadros, um pedido por vez: dois pedidos da mesma prova não se misturam.</summary>
    public SemaphoreSlim Vez { get; } = new(1, 1);

    /// <summary>
    /// Processa os quadros, em ordem, até a prova terminar. Na de cadastro,
    /// aprovada a primeira, os quadros seguintes já são da segunda.
    /// </summary>
    /// <exception cref="BadHttpRequestException">Os quadros não estão em ordem, ou um deles não é imagem.</exception>
    public void Receber(IReadOnlyList<QuadroRecebido> quadros, DateTimeOffset agora)
    {
        UltimoContato = agora;

        // A ordem é conferida antes de qualquer quadro entrar: o pedido fora de ordem não muda a prova.
        var anterior = _ultimoEm;

        for (var i = 0; i < quadros.Count; i++)
        {
            if (quadros[i].Em <= anterior)
            {
                throw new BadHttpRequestException(string.Create(
                    CultureInfo.GetCultureInfo("pt-BR"),
                    $"O quadro {i + 1} não é posterior ao anterior: os quadros vêm na ordem em que a câmera os tirou."));
            }

            anterior = quadros[i].Em;
        }

        foreach (var quadro in quadros)
        {
            if (Pronta || Recusa is not null)
            {
                return;
            }

            var instante = AbertaEm + TimeSpan.FromMilliseconds(quadro.Em);

            if (instante > agora + AdiantamentoMaximo)
            {
                Recusa = NoFuturo;

                return;
            }

            if (agora - instante > AtrasoMaximo)
            {
                Recusa = Atrasados;

                return;
            }

            if (!Atual.Processar(quadro.Imagem, instante))
            {
                throw new BadHttpRequestException("Um dos quadros não é uma imagem JPEG, PNG ou WebP.");
            }

            _ultimoEm = quadro.Em;

            if (Atual.Resultado is not { } resultado)
            {
                continue;
            }

            if (!resultado.Aprovada)
            {
                Recusa = resultado.Mensagem;

                return;
            }

            _aprovadas.Add(resultado);

            if (!Pronta)
            {
                Atual = _fabrica.Nova(Desafio.Sortear());
            }
        }
    }

    /// <summary>Recusa a prova depois de aprovada, quando o rosto não identificou ou o cadastro não passou.</summary>
    public void Recusar(string motivo) => Recusa = motivo;
}

/// <summary>
/// As provas de vida em andamento, na memória do servidor. Cada uma dura no
/// máximo 90 segundos, e some depois de 15 sem quadro.
/// </summary>
/// <remarks>
/// A prova não vai para o banco: os quadros não ficam em lugar nenhum, e o
/// que sobra dela é a marcação ou o modelo do rosto cifrado. Por isso, com
/// mais de uma instância da API, cada prova tem de voltar à instância que a
/// abriu (Parte 8).
/// </remarks>
internal sealed class ProvasEmAndamento(TimeProvider relogio, IFabricaDeProvas fabrica)
{
    /// <summary>Cada prova ocupa uns 11 ms de processador por quadro; 64 ao mesmo tempo, a 10 quadros por segundo, são uns 7 núcleos.</summary>
    public const int MaximoAoMesmoTempo = 64;

    public static readonly TimeSpan DuracaoMaxima = TimeSpan.FromSeconds(90);

    public static readonly TimeSpan MaximoSemQuadros = TimeSpan.FromSeconds(15);

    private readonly ConcurrentDictionary<Guid, SessaoNaCamera> _sessoes = new();

    /// <summary>
    /// Abre a prova. Quem já tinha uma aberta perde a anterior: o aparelho
    /// recomeçou.
    /// </summary>
    public SessaoNaCamera Abrir(DonoDaProva dono, Finalidade finalidade, Cpf trabalhador, Guid? estabelecimento, Coletor? coletor)
    {
        var agora = relogio.GetUtcNow();

        foreach (var sessao in _sessoes.Values)
        {
            if (sessao.Dono == dono || Vencida(sessao, agora))
            {
                _sessoes.TryRemove(sessao.Id, out _);
            }
        }

        if (_sessoes.Count >= MaximoAoMesmoTempo)
        {
            throw new MuitasProvasAoMesmoTempo("Há provas de vida demais ao mesmo tempo. Tente de novo em alguns segundos, ou marque pelo código pessoal.");
        }

        var nova = new SessaoNaCamera(Guid.NewGuid(), dono, finalidade, trabalhador, estabelecimento, coletor, agora, fabrica);
        _sessoes[nova.Id] = nova;

        return nova;
    }

    /// <summary>A prova aberta por este dono, ainda no prazo.</summary>
    /// <exception cref="NaoEncontrado">A prova não existe, venceu, ou é de outro.</exception>
    public SessaoNaCamera Obter(Guid id, DonoDaProva dono)
    {
        if (!_sessoes.TryGetValue(id, out var sessao) || sessao.Dono != dono)
        {
            throw new NaoEncontrado("Esta prova de vida não existe mais. Comece outra.");
        }

        if (Vencida(sessao, relogio.GetUtcNow()))
        {
            _sessoes.TryRemove(id, out _);

            throw new NaoEncontrado("Esta prova de vida passou do tempo e foi encerrada. Comece outra.");
        }

        return sessao;
    }

    public bool Encerrar(Guid id) => _sessoes.TryRemove(id, out _);

    private static bool Vencida(SessaoNaCamera sessao, DateTimeOffset agora) =>
        agora - sessao.AbertaEm > DuracaoMaxima || agora - sessao.UltimoContato > MaximoSemQuadros;
}
