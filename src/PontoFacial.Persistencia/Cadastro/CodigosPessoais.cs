using System.Security.Cryptography;
using System.Text;
using PontoFacial.Dominio.Cadastro;
using PontoFacial.Dominio.Documentos;

namespace PontoFacial.Persistencia.Cadastro;

/// <summary>
/// A pimenta do código pessoal: um segredo de 32 bytes que fica fora do
/// banco, como a chave mestra (ADR-0018).
/// </summary>
/// <remarks>
/// Seis dígitos são um milhão de códigos, e um milhão de tentativas é pouco
/// para quem tem o banco copiado, por mais lento que seja o hash. Com a
/// pimenta, o hash depende de um segredo que a cópia do banco não leva.
/// </remarks>
public sealed class PimentaDoCodigo
{
    public const int Tamanho = 32;

    private readonly byte[] _segredo;

    public PimentaDoCodigo(ReadOnlySpan<byte> segredo)
    {
        if (segredo.Length != Tamanho)
        {
            throw new ArgumentException($"A pimenta do código pessoal tem {Tamanho} bytes; vieram {segredo.Length}.", nameof(segredo));
        }

        _segredo = segredo.ToArray();
    }

    /// <summary>A pimenta em base64, como fica num arquivo de segredo.</summary>
    public static PimentaDoCodigo DeBase64(string base64)
    {
        ArgumentNullException.ThrowIfNull(base64);

        return new PimentaDoCodigo(Convert.FromBase64String(base64));
    }

    /// <summary>
    /// O código temperado com a pimenta, amarrado à empresa e ao CPF: o hash
    /// de um trabalhador copiado para a linha de outro não confere.
    /// </summary>
    internal byte[] Temperar(Guid empresa, Cpf trabalhador, CodigoPessoal codigo) =>
        HMACSHA256.HashData(_segredo, Encoding.UTF8.GetBytes($"ponto-facial:codigo-pessoal:v1|{empresa}|{trabalhador.Numero}|{codigo.Digitos}"));
}

/// <summary>O que deu a conferência de um código digitado no coletor.</summary>
public enum ResultadoDoCodigo
{
    Conferiu = 1,

    /// <summary>O código não é o do trabalhador, ou o trabalhador não tem código. As duas respostas são iguais para quem digitou.</summary>
    NaoConferiu = 2,

    /// <summary>Erros demais em seguida: o código não é conferido até o fim do bloqueio.</summary>
    Bloqueado = 3,
}

/// <param name="Resultado">Se conferiu.</param>
/// <param name="BloqueadoAte">Quando o código volta a ser aceito, se está bloqueado.</param>
public sealed record ConferenciaDoCodigo(ResultadoDoCodigo Resultado, DateTimeOffset? BloqueadoAte = null);

/// <summary>O código pessoal de um trabalhador, sem o código: quando foi definido e se está bloqueado.</summary>
public sealed record SituacaoDoCodigo(DateTimeOffset DefinidoEm, DateTimeOffset? BloqueadoAte);

/// <summary>
/// O código pessoal de cada trabalhador da empresa: definido por ele,
/// conferido no coletor, apagado pelo RH quando ele o esquece (ADR-0018).
/// </summary>
/// <remarks>
/// <para>
/// O banco guarda o PBKDF2 do código temperado com a pimenta, com um sal por
/// linha. A conferência conta os erros seguidos e, no quinto, bloqueia o
/// código por 15 minutos: quem tenta adivinhar faz 5 tentativas a cada 15
/// minutos, e o milhão de códigos fica fora de alcance.
/// </para>
/// <para>
/// Quem não tem código leva a mesma resposta de quem errou, e no mesmo
/// tempo: o hash é calculado do mesmo jeito, sobre um sal qualquer. O
/// coletor não serve para descobrir quais CPFs têm código.
/// </para>
/// </remarks>
public sealed class CodigosPessoais
{
    public const int ErrosAteOBloqueio = 5;

    /// <summary>As iterações do PBKDF2 com SHA-256. O que protege a cópia do banco é a pimenta; as iterações protegem a pimenta vazada.</summary>
    public const int Iteracoes = 100_000;

    public const int TamanhoDoSal = 16;

    public static readonly TimeSpan Bloqueio = TimeSpan.FromMinutes(15);

    private const string Gravacao = """
        insert into ponto.codigos_pessoais (empregador_id, cpf, sal, iteracoes, hash, definido_em, erros_seguidos, bloqueado_ate)
        values ($1, $2, $3, $4, $5, $6, 0, null)
        on conflict (empregador_id, cpf) do update set
            sal = excluded.sal,
            iteracoes = excluded.iteracoes,
            hash = excluded.hash,
            definido_em = excluded.definido_em,
            erros_seguidos = 0,
            bloqueado_ate = null
        """;

    private const string LerParaConferir = "select sal, iteracoes, hash, erros_seguidos, bloqueado_ate from ponto.codigos_pessoais where cpf = $1 for update";

    private const string LerSituacao = "select definido_em, bloqueado_ate from ponto.codigos_pessoais where cpf = $1";

    private const string GravarErros = "update ponto.codigos_pessoais set erros_seguidos = $2, bloqueado_ate = $3 where cpf = $1";

    private const string Apagacao = "delete from ponto.codigos_pessoais where cpf = $1";

    /// <summary>O sal da conta feita para quem não tem código: só para gastar o mesmo tempo.</summary>
    private static readonly byte[] SalDeQuemNaoTem = new byte[TamanhoDoSal];

    private readonly EmpresaNoBanco _empresa;

    private readonly PimentaDoCodigo _pimenta;

    internal CodigosPessoais(EmpresaNoBanco empresa, PimentaDoCodigo pimenta)
    {
        _empresa = empresa;
        _pimenta = pimenta;
    }

    /// <summary>Define o código, no lugar do que o trabalhador tinha, e zera os erros.</summary>
    public Task Definir(Cpf trabalhador, CodigoPessoal codigo, DateTimeOffset em, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(trabalhador);
        ArgumentNullException.ThrowIfNull(codigo);

        return _empresa.Transacao(
            async sessao =>
            {
                await Trabalhadores.Obter(sessao, trabalhador);
                var sal = RandomNumberGenerator.GetBytes(TamanhoDoSal);

                return await sessao.Executar(
                    Gravacao,
                    _empresa.Id,
                    trabalhador.Numero,
                    sal,
                    Iteracoes,
                    Calcular(trabalhador, codigo, sal, Iteracoes),
                    Instantes.Utc(em));
            },
            cancelamento);
    }

    /// <summary>
    /// Confere o código digitado e conta o erro. O bloqueio vencido zera a
    /// contagem; o acerto também.
    /// </summary>
    public Task<ConferenciaDoCodigo> Conferir(Cpf trabalhador, CodigoPessoal digitado, DateTimeOffset em, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(trabalhador);
        ArgumentNullException.ThrowIfNull(digitado);

        return _empresa.Transacao(
            async sessao =>
            {
                var guardado = await sessao.LerUma(
                    LerParaConferir,
                    linha => new Guardado(
                        linha.GetFieldValue<byte[]>(0),
                        linha.GetInt32(1),
                        linha.GetFieldValue<byte[]>(2),
                        linha.GetInt16(3),
                        linha.IsDBNull(4) ? null : linha.GetFieldValue<DateTimeOffset>(4)),
                    trabalhador.Numero);

                if (guardado is null)
                {
                    Calcular(trabalhador, digitado, SalDeQuemNaoTem, Iteracoes);

                    return new ConferenciaDoCodigo(ResultadoDoCodigo.NaoConferiu);
                }

                if (guardado.BloqueadoAte is { } ate && ate > em)
                {
                    return new ConferenciaDoCodigo(ResultadoDoCodigo.Bloqueado, ate);
                }

                if (CryptographicOperations.FixedTimeEquals(Calcular(trabalhador, digitado, guardado.Sal, guardado.Iteracoes), guardado.Hash))
                {
                    await sessao.Executar(GravarErros, trabalhador.Numero, (short)0, null);

                    return new ConferenciaDoCodigo(ResultadoDoCodigo.Conferiu);
                }

                var erros = (short)((guardado.BloqueadoAte is null ? guardado.ErrosSeguidos : 0) + 1);

                if (erros < ErrosAteOBloqueio)
                {
                    await sessao.Executar(GravarErros, trabalhador.Numero, erros, null);

                    return new ConferenciaDoCodigo(ResultadoDoCodigo.NaoConferiu);
                }

                var bloqueadoAte = em + Bloqueio;
                await sessao.Executar(GravarErros, trabalhador.Numero, erros, Instantes.Utc(bloqueadoAte));

                return new ConferenciaDoCodigo(ResultadoDoCodigo.Bloqueado, bloqueadoAte);
            },
            cancelamento);
    }

    /// <summary>Se o trabalhador tem código, e desde quando; nada se não tem.</summary>
    public Task<SituacaoDoCodigo?> Situacao(Cpf trabalhador, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(trabalhador);

        return _empresa.Transacao(
            sessao => sessao.LerUma(
                LerSituacao,
                linha => new SituacaoDoCodigo(linha.GetFieldValue<DateTimeOffset>(0), linha.IsDBNull(1) ? null : linha.GetFieldValue<DateTimeOffset>(1)),
                trabalhador.Numero),
            cancelamento);
    }

    /// <summary>Apaga o código que o trabalhador esqueceu: ele define outro. Devolve se havia um.</summary>
    public Task<bool> Apagar(Cpf trabalhador, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(trabalhador);

        return _empresa.Transacao(async sessao => await sessao.Executar(Apagacao, trabalhador.Numero) > 0, cancelamento);
    }

    private byte[] Calcular(Cpf trabalhador, CodigoPessoal codigo, byte[] sal, int iteracoes)
    {
        var temperado = _pimenta.Temperar(_empresa.Id, trabalhador, codigo);

        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(temperado, sal, iteracoes, HashAlgorithmName.SHA256, 32);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(temperado);
        }
    }

    private sealed record Guardado(byte[] Sal, int Iteracoes, byte[] Hash, short ErrosSeguidos, DateTimeOffset? BloqueadoAte);
}
