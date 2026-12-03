using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Comum;
using PontoFacial.Persistencia;

namespace PontoFacial.Api.Vivacidade;

/// <summary>
/// Só em desenvolvimento: as provas de vida gravadas para medir a falsa
/// rejeição com gente de verdade (ADR-0022). Cada prova vai para uma pasta,
/// com os quadros como o servidor os recebeu, o tempo de cada um, o desafio,
/// a condição e o resultado. A ferramenta de ensaio da Parte 3 refaz as
/// provas e conta as recusadas.
/// </summary>
/// <remarks>
/// <para>
/// É a única exceção a "os quadros não ficam em lugar nenhum" (ADR-0020), e
/// por isso é estreita: a rota só existe no ambiente Development, a pasta é
/// dita a cada subida da API, e tem de ficar fora do repositório.
/// </para>
/// <para>
/// A prova é a de verdade, com o reconhecedor e o critério da API. Ela não
/// identifica ninguém: não há trabalhador, cadastro nem marcação.
/// </para>
/// </remarks>
internal sealed class GravacoesDeProvas(IFabricaDeProvas fabrica, TimeProvider relogio, IConfiguration configuracao)
{
    public const string ChaveDaPasta = "Desenvolvimento:PastaDasGravacoes";

    public const string Desligada =
        "A gravação está desligada. Suba a API com --Desenvolvimento:PastaDasGravacoes \"<pasta fora do repositório>\".";

    private static readonly DonoDaProva DoEnsaio = new(Guid.Empty, "ensaio", "gravacao");

    private readonly ConcurrentDictionary<Guid, (SessaoNaCamera Sessao, FabricaQueGrava Gravadora)> _abertas = new();

    /// <summary>A pasta das gravações, conferida: existe na configuração e fica fora do repositório.</summary>
    /// <exception cref="NaoEncontrado">A gravação está desligada.</exception>
    public string Pasta()
    {
        if (configuracao[ChaveDaPasta] is not { Length: > 0 } configurada)
        {
            throw new NaoEncontrado(Desligada);
        }

        var pasta = Path.GetFullPath(configurada);

        for (var acima = new DirectoryInfo(pasta); acima is not null; acima = acima.Parent)
        {
            if (File.Exists(Path.Combine(acima.FullName, "PontoFacial.slnx")) || Directory.Exists(Path.Combine(acima.FullName, ".git")))
            {
                throw new ExcecaoDeDominio($"A pasta das gravações fica dentro do repositório {acima.FullName}: os quadros do rosto não podem ir para o Git. Escolha uma pasta fora dele.");
            }
        }

        Directory.CreateDirectory(pasta);

        return pasta;
    }

    /// <summary>Quantas provas a pasta tem, e quantas a prova de vida aprovou.</summary>
    public (int Gravadas, int Aprovadas) Contar()
    {
        var sessoes = Directory.GetDirectories(Pasta())
            .Select(sessao => Path.Combine(sessao, "sessao.txt"))
            .Where(File.Exists)
            .Select(File.ReadAllLines)
            .ToList();

        return (sessoes.Count, sessoes.Count(linhas => linhas.Contains("resultado=Aprovada", StringComparer.Ordinal)));
    }

    /// <summary>Abre a prova numa pasta nova. A que estava aberta, se havia, é descartada: só uma pessoa grava por vez.</summary>
    public SessaoNaCamera Abrir(string condicao)
    {
        if (condicao.Length > 100 || condicao.Any(char.IsControl))
        {
            throw new ExcecaoDeDominio("A condição é um texto curto, de até 100 caracteres, numa linha só.");
        }

        var pasta = Pasta();

        foreach (var id in _abertas.Keys)
        {
            Cancelar(id);
        }

        var agora = relogio.GetUtcNow();
        var nova = Guid.NewGuid();
        var daSessao = Path.Combine(pasta, string.Create(CultureInfo.InvariantCulture, $"{agora:yyyyMMdd-HHmmss}-{nova.ToString("N")[..6]}"));
        Directory.CreateDirectory(daSessao);

        var gravadora = new FabricaQueGrava(fabrica, daSessao, condicao.Trim());
        var sessao = new SessaoNaCamera(nova, DoEnsaio, Finalidade.Marcacao, null, null, null, agora, gravadora);
        _abertas[nova] = (sessao, gravadora);

        return sessao;
    }

    /// <exception cref="NaoEncontrado">A gravação não existe mais.</exception>
    public SessaoNaCamera Obter(Guid id)
    {
        if (!_abertas.TryGetValue(id, out var aberta))
        {
            throw new NaoEncontrado("Esta gravação não existe mais. Comece outra.");
        }

        var agora = relogio.GetUtcNow();

        if (agora - aberta.Sessao.AbertaEm > ProvasEmAndamento.DuracaoMaxima || agora - aberta.Sessao.UltimoContato > ProvasEmAndamento.MaximoSemQuadros)
        {
            Cancelar(id);

            throw new NaoEncontrado("Esta gravação passou do tempo e foi descartada. Comece outra.");
        }

        return aberta.Sessao;
    }

    /// <summary>
    /// A prova terminou: o resultado vai para o <c>sessao.txt</c>, e a pasta
    /// fica. Uma recusa do servidor, como os quadros atrasados, também conta.
    /// </summary>
    /// <returns>O resultado da prova de vida, se ela chegou a um, e o nome da pasta da sessão.</returns>
    public (ProvaDeVida? Resultado, string Sessao) Encerrar(Guid id, string? recusa)
    {
        if (!_abertas.TryRemove(id, out var aberta))
        {
            throw new NaoEncontrado("Esta gravação não existe mais. Comece outra.");
        }

        return (aberta.Gravadora.Fechar(recusa), Path.GetFileName(aberta.Gravadora.Pasta));
    }

    /// <summary>A pessoa desistiu, ou abriu outra: a pasta sai, porque não é uma recusa da prova de vida.</summary>
    public bool Cancelar(Guid id)
    {
        if (!_abertas.TryRemove(id, out var aberta))
        {
            return false;
        }

        Directory.Delete(aberta.Gravadora.Pasta, recursive: true);

        return true;
    }
}

/// <summary>A fábrica que entrega a prova de verdade, e grava os quadros dela.</summary>
internal sealed class FabricaQueGrava(IFabricaDeProvas fabrica, string pasta, string condicao) : IFabricaDeProvas
{
    private ProvaQueGrava? _prova;

    public string Pasta => pasta;

    public IProvaNaCamera Nova(Desafio desafio) => _prova = new ProvaQueGrava(fabrica.Nova(desafio), desafio, pasta);

    /// <summary>
    /// Escreve o <c>sessao.txt</c>: o desafio, a taxa de quadros que o
    /// aplicativo pede, a condição e o resultado — o da prova de vida, com as
    /// retomadas (ADR-0023), ou a recusa do servidor.
    /// </summary>
    public ProvaDeVida? Fechar(string? recusa)
    {
        var prova = _prova ?? throw new InvalidOperationException("A gravação não chegou a abrir a prova.");
        var resultado = prova.Resultado;
        var texto = new StringBuilder();
        texto.Append(CultureInfo.InvariantCulture, $"desafio={string.Join(',', prova.Desafio.Movimentos)}\n");
        texto.Append(CultureInfo.InvariantCulture, $"quadros-por-segundo={Rotas.ProvaDeVidaRotas.QuadrosPorSegundo}\n");
        texto.Append(CultureInfo.InvariantCulture, $"condicao={condicao}\n");
        texto.Append(CultureInfo.InvariantCulture, $"resultado={(resultado is { Aprovada: true } ? "Aprovada" : "Recusada")}\n");
        texto.Append(CultureInfo.InvariantCulture, $"motivo={resultado?.Motivo?.ToString() ?? (resultado is null ? recusa : null)}\n");
        texto.Append(CultureInfo.InvariantCulture, $"menor-relevo={resultado?.MenorRelevo?.ToString("0.0000", CultureInfo.InvariantCulture)}\n");
        texto.Append(CultureInfo.InvariantCulture, $"retomadas={resultado?.Retomadas}\n");
        File.WriteAllText(Path.Combine(pasta, "sessao.txt"), texto.ToString());
        File.WriteAllLines(Path.Combine(pasta, "tempos.txt"), prova.Tempos.Select(tempo => tempo.ToString(CultureInfo.InvariantCulture)));

        return resultado;
    }
}

/// <summary>
/// A prova de verdade, com cada quadro que ela processou gravado: o arquivo
/// como chegou e o tempo dele, em milissegundos desde o primeiro.
/// </summary>
internal sealed class ProvaQueGrava(IProvaNaCamera prova, Desafio desafio, string pasta) : IProvaNaCamera
{
    private readonly List<long> _tempos = [];

    private DateTimeOffset? _primeiro;

    public Desafio Desafio => desafio;

    public IReadOnlyList<long> Tempos => _tempos.AsReadOnly();

    public string? Instrucao => prova.Instrucao;

    public string? Aviso => prova.Aviso;

    public Movimento? MovimentoPedido => prova.MovimentoPedido;

    public ProvaDeVida? Resultado => prova.Resultado;

    public bool Processar(ReadOnlyMemory<byte> quadro, DateTimeOffset em)
    {
        if (!prova.Processar(quadro, em))
        {
            return false;
        }

        _primeiro ??= em;
        File.WriteAllBytes(Path.Combine(pasta, string.Create(CultureInfo.InvariantCulture, $"{_tempos.Count:D4}.jpg")), quadro.ToArray());
        _tempos.Add((long)Math.Round((em - _primeiro.Value).TotalMilliseconds));

        return true;
    }
}
