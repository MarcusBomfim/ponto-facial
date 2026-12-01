using PontoFacial.Dominio.Cadastro;

namespace PontoFacial.Persistencia.Cadastro;

/// <summary>Os estabelecimentos da empresa: cada um com o seu registro de ponto.</summary>
public sealed class Estabelecimentos
{
    private const string Inserir = "insert into ponto.estabelecimentos (id, empregador_id, local, fuso) values ($1, $2, $3, $4)";

    private const string Ler = "select local, fuso from ponto.estabelecimentos where id = $1";

    /// <summary>A última mudança do trabalhador em cada registro diz se ele está incluído nele.</summary>
    private const string OndeIncluido = """
        select e.id, e.local
        from ponto.estabelecimentos e
        cross join lateral (
            select o.mudanca
            from ponto.operacoes o
            where o.estabelecimento_id = e.id and o.tipo = 5 and o.cpf = $1
            order by o.nsr desc
            limit 1
        ) ultima
        where ultima.mudanca <> 'E'
        order by e.local, e.id
        """;

    private readonly EmpresaNoBanco _empresa;

    internal Estabelecimentos(EmpresaNoBanco empresa) => _empresa = empresa;

    /// <summary>Cadastra o estabelecimento, que tem de ser do empregador desta empresa, e devolve o id dele.</summary>
    public Task<Guid> Cadastrar(Estabelecimento estabelecimento, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(estabelecimento);

        return _empresa.Transacao(
            async sessao =>
            {
                var empregador = await _empresa.Empregador(sessao);

                if (empregador.Documento != estabelecimento.Empregador.Documento)
                {
                    throw new InvalidOperationException(
                        $"O estabelecimento é do empregador {estabelecimento.Empregador.Documento}, e esta empresa é o {empregador.Documento}.");
                }

                var id = Guid.CreateVersion7();
                await sessao.Executar(Inserir, id, _empresa.Id, estabelecimento.Local, estabelecimento.Fuso.Id);

                return id;
            },
            cancelamento);
    }

    /// <summary>O estabelecimento, com o empregador como está cadastrado.</summary>
    public Task<Estabelecimento> Obter(Guid id, CancellationToken cancelamento = default) =>
        _empresa.Transacao(sessao => Obter(sessao, id), cancelamento);

    /// <summary>
    /// Os estabelecimentos em cujo registro o trabalhador está incluído agora:
    /// onde ele pode marcar. É o que o aplicativo mostra para ele escolher.
    /// </summary>
    public Task<IReadOnlyList<EstabelecimentoDoTrabalhador>> OndeEstaIncluido(Dominio.Documentos.Cpf trabalhador, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(trabalhador);

        return _empresa.Transacao(
            sessao => sessao.Ler(OndeIncluido, linha => new EstabelecimentoDoTrabalhador(linha.GetGuid(0), linha.GetString(1)), trabalhador.Numero),
            cancelamento);
    }

    internal async Task<Estabelecimento> Obter(Sessao sessao, Guid id)
    {
        var linha = await sessao.LerUma(Ler, linha => new Linha(linha.GetString(0), linha.GetString(1)), id)
            ?? throw new NaoEncontrado($"O estabelecimento {id} não está cadastrado nesta empresa.");

        var empregador = await _empresa.Empregador(sessao);

        return Leitura.Validada(() => Estabelecimento.Novo(empregador, linha.Local, linha.Fuso), $"O estabelecimento {id}");
    }

    private sealed record Linha(string Local, string Fuso);
}

/// <summary>Um estabelecimento onde o trabalhador está incluído: o id e o endereço.</summary>
public sealed record EstabelecimentoDoTrabalhador(Guid Id, string Local);
