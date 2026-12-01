using System.Security.Cryptography;
using Npgsql;
using PontoFacial.Dominio.Cadastro;
using PontoFacial.Dominio.Testes;
using PontoFacial.Persistencia.Cadastro;

namespace PontoFacial.Persistencia.Testes.Cadastro;

/*
 * O código pessoal no banco (ADR-0018): o PBKDF2 do código com a pimenta,
 * um sal por linha, e o bloqueio no quinto erro seguido.
 */
public sealed class CodigosPessoaisNoBancoTests(BancoDeTestes banco)
{
    private static readonly PimentaDoCodigo Pimenta = new(RandomNumberGenerator.GetBytes(PimentaDoCodigo.Tamanho));

    private static readonly CodigoPessoal DoJoao = CodigoPessoal.Novo("402719", Exemplos.Joao.Cpf);

    private static readonly CodigoPessoal Errado = CodigoPessoal.Digitado("402718");

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task O_codigo_definido_confere_e_o_banco_guarda_so_o_hash_com_sal()
    {
        var codigos = await ComOJoao();

        await codigos.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);

        Assert.Equal(ResultadoDoCodigo.Conferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 7, 58), Cancelamento)).Resultado);
        Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 7, 59), Cancelamento)).Resultado);

        var situacao = await codigos.Situacao(Exemplos.Joao.Cpf, Cancelamento);
        Assert.Equal(Exemplos.Em(23, 7, 0), situacao!.DefinidoEm);
        Assert.Null(situacao.BloqueadoAte);

        // Nem os dígitos nem os bytes deles estão em coluna nenhuma.
        await using var comando = banco.Dono.CreateCommand(
            "select encode(sal, 'hex'), encode(hash, 'hex'), iteracoes, row_to_json(c)::text from ponto.codigos_pessoais c where cpf = $1");
        comando.Parameters.Add(new NpgsqlParameter { Value = Exemplos.Joao.Cpf.Numero });
        await using var leitor = await comando.ExecuteReaderAsync(Cancelamento);
        Assert.True(await leitor.ReadAsync(Cancelamento));

        Assert.Equal(32, leitor.GetString(0).Length);
        Assert.Equal(64, leitor.GetString(1).Length);
        Assert.Equal(CodigosPessoais.Iteracoes, leitor.GetInt32(2));
        Assert.DoesNotContain("402719", leitor.GetString(3), StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexStringLower("402719"u8), leitor.GetString(3), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_mesmo_codigo_de_dois_trabalhadores_tem_sal_e_hash_diferentes_e_trocar_as_linhas_nao_confere()
    {
        var (empresa, _) = await banco.NovaEmpresa();
        await empresa.Trabalhadores.Gravar(Exemplos.Joao, Cancelamento);
        await empresa.Trabalhadores.Gravar(Exemplos.Maria, Cancelamento);
        var codigos = empresa.CodigosPessoais(Pimenta);
        var mesmo = CodigoPessoal.Novo("402719", Exemplos.Maria.Cpf);

        await codigos.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);
        await codigos.Definir(Exemplos.Maria.Cpf, mesmo, Exemplos.Em(23, 7, 0), Cancelamento);

        Assert.Equal(2L, await banco.ComoAplicacao(empresa.Id, "select count(distinct hash) + count(distinct sal) - 2 from ponto.codigos_pessoais"));

        // O hash e o sal da Maria copiados para a linha do João: o código dela não abre a linha dele.
        await banco.ComoDono(
            """
            update ponto.codigos_pessoais j set sal = m.sal, hash = m.hash
            from ponto.codigos_pessoais m
            where j.empregador_id = $1 and m.empregador_id = $1 and j.cpf = $2 and m.cpf = $3
            """,
            empresa.Id,
            Exemplos.Joao.Cpf.Numero,
            Exemplos.Maria.Cpf.Numero);

        Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 7, 58), Cancelamento)).Resultado);
    }

    [Fact]
    public async Task Sem_a_pimenta_certa_o_codigo_certo_nao_confere()
    {
        var (empresa, _) = await banco.NovaEmpresa();
        await empresa.Trabalhadores.Gravar(Exemplos.Joao, Cancelamento);
        await empresa.CodigosPessoais(Pimenta).Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);

        var outraPimenta = new PimentaDoCodigo(RandomNumberGenerator.GetBytes(PimentaDoCodigo.Tamanho));

        Assert.Equal(
            ResultadoDoCodigo.NaoConferiu,
            (await empresa.CodigosPessoais(outraPimenta).Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 7, 58), Cancelamento)).Resultado);
    }

    [Fact]
    public async Task No_quinto_erro_seguido_o_codigo_bloqueia_por_15_minutos_nem_o_certo_passa_e_depois_a_contagem_recomeca()
    {
        var codigos = await ComOJoao();
        await codigos.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);
        var certo = CodigoPessoal.Digitado("402719");

        for (var erro = 1; erro <= 4; erro++)
        {
            Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 7, 50), Cancelamento)).Resultado);
        }

        var quinto = await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 7, 51), Cancelamento);
        var oCertoNoBloqueio = await codigos.Conferir(Exemplos.Joao.Cpf, certo, Exemplos.Em(23, 8, 5), Cancelamento);
        var oCertoDepois = await codigos.Conferir(Exemplos.Joao.Cpf, certo, Exemplos.Em(23, 8, 6), Cancelamento);

        Assert.Equal(new ConferenciaDoCodigo(ResultadoDoCodigo.Bloqueado, Exemplos.Em(23, 8, 6)), quinto);
        Assert.Equal(ResultadoDoCodigo.Bloqueado, oCertoNoBloqueio.Resultado);
        Assert.Equal(Exemplos.Em(23, 8, 6), oCertoNoBloqueio.BloqueadoAte);
        Assert.Equal(new ConferenciaDoCodigo(ResultadoDoCodigo.Conferiu), oCertoDepois);
        Assert.Null((await codigos.Situacao(Exemplos.Joao.Cpf, Cancelamento))!.BloqueadoAte);
    }

    [Fact]
    public async Task O_bloqueio_vencido_zera_a_contagem_e_o_acerto_tambem()
    {
        var codigos = await ComOJoao();
        await codigos.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);

        for (var erro = 1; erro <= 5; erro++)
        {
            await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 7, 50), Cancelamento);
        }

        // Vencido o bloqueio, um erro é o primeiro de uma nova contagem: mais quatro não bloqueiam.
        for (var erro = 1; erro <= 4; erro++)
        {
            Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 9, 0), Cancelamento)).Resultado);
        }

        Assert.Equal(ResultadoDoCodigo.Conferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 9, 1), Cancelamento)).Resultado);

        for (var erro = 1; erro <= 4; erro++)
        {
            Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 9, 2), Cancelamento)).Resultado);
        }
    }

    [Fact]
    public async Task Quem_nao_tem_codigo_leva_a_mesma_resposta_de_quem_errou_e_trocar_o_codigo_zera_os_erros()
    {
        var codigos = await ComOJoao();

        Assert.Equal(new ConferenciaDoCodigo(ResultadoDoCodigo.NaoConferiu), await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 7, 50), Cancelamento));
        Assert.Null(await codigos.Situacao(Exemplos.Joao.Cpf, Cancelamento));

        await codigos.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);

        for (var erro = 1; erro <= 4; erro++)
        {
            await codigos.Conferir(Exemplos.Joao.Cpf, Errado, Exemplos.Em(23, 7, 50), Cancelamento);
        }

        await codigos.Definir(Exemplos.Joao.Cpf, CodigoPessoal.Novo("830516", Exemplos.Joao.Cpf), Exemplos.Em(23, 7, 55), Cancelamento);

        Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 7, 56), Cancelamento)).Resultado);
        Assert.Equal(ResultadoDoCodigo.Conferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("830516"), Exemplos.Em(23, 7, 57), Cancelamento)).Resultado);
    }

    [Fact]
    public async Task O_rh_apaga_o_codigo_esquecido_e_so_quem_esta_cadastrado_tem_codigo()
    {
        var codigos = await ComOJoao();
        await codigos.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);

        Assert.True(await codigos.Apagar(Exemplos.Joao.Cpf, Cancelamento));
        Assert.False(await codigos.Apagar(Exemplos.Joao.Cpf, Cancelamento));
        Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await codigos.Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 7, 58), Cancelamento)).Resultado);

        var erro = await Assert.ThrowsAsync<NaoEncontrado>(() => codigos.Definir(Exemplos.Maria.Cpf, CodigoPessoal.Novo("402719", Exemplos.Maria.Cpf), Exemplos.Em(23, 7, 0), Cancelamento));
        Assert.Equal("O trabalhador 111.444.777-35 não está cadastrado nesta empresa.", erro.Message);
    }

    [Fact]
    public async Task Uma_empresa_nao_ve_nem_confere_o_codigo_de_outra()
    {
        var horizonte = await ComOJoao();
        var (aurora, _) = await banco.NovaEmpresa("Construtora Aurora Ltda.");
        await aurora.Trabalhadores.Gravar(Exemplos.Joao, Cancelamento);
        await horizonte.Definir(Exemplos.Joao.Cpf, DoJoao, Exemplos.Em(23, 7, 0), Cancelamento);

        Assert.Equal(ResultadoDoCodigo.NaoConferiu, (await aurora.CodigosPessoais(Pimenta).Conferir(Exemplos.Joao.Cpf, CodigoPessoal.Digitado("402719"), Exemplos.Em(23, 7, 58), Cancelamento)).Resultado);
        Assert.Equal(0L, await banco.ComoAplicacao(aurora.Id, "select count(*) from ponto.codigos_pessoais"));
        Assert.Equal(0L, await banco.ComoAplicacao(null, "select count(*) from ponto.codigos_pessoais"));
    }

    private async Task<CodigosPessoais> ComOJoao()
    {
        var (empresa, _) = await banco.NovaEmpresa();
        await empresa.Trabalhadores.Gravar(Exemplos.Joao, Cancelamento);

        return empresa.CodigosPessoais(Pimenta);
    }
}
