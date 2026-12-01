using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using PontoFacial.Api.Rotas;
using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Registro;
using PontoFacial.Dominio.Testes;

namespace PontoFacial.Api.Testes;

/*
 * O tablet da portaria (ADR-0018 e ADR-0020): o trabalhador marca pelo CPF e
 * pelo código pessoal; o quiosque não é ninguém, marca no estabelecimento
 * dele e não lê o ponto de ninguém.
 */
public sealed class QuiosqueTests(ApiDeTestes api) : IClassFixture<ApiDeTestes>
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task O_quiosque_mostra_onde_esta_e_marca_pelo_cpf_e_o_codigo_como_dispositivo_eletronico()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);
        await DefinirOCodigoDoJoao(cenario);

        var onde = await (await quiosque.GetAsync("/api/quiosque", Cancelamento)).Ler<JsonElement>();
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 58, 31));
        var resposta = await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "529.982.247-25", codigo = "402719" }, Cancelamento);
        var marcacao = await resposta.Ler<JsonElement>();

        Assert.Equal("Rua das Palmeiras, 100 - Santos/SP", onde.GetProperty("local").GetString());
        Assert.Equal("America/Sao_Paulo", onde.GetProperty("fuso").GetString());
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Equal("João da Silva", marcacao.GetProperty("trabalhador").GetString());
        Assert.Equal("2026-11-23T07:58-03:00", marcacao.GetProperty("marcadaEm").GetString());
        Assert.Equal($"/api/estabelecimentos/{cenario.Obra}/marcacoes/4/comprovante", resposta.Headers.Location?.ToString());

        var gravada = Assert.IsType<MarcacaoDePonto>((await cenario.Empresa.Registros.Operacoes(cenario.Obra, 4, cancelamento: Cancelamento))[0]);
        Assert.Equal(Coletor.DispositivoEletronico, gravada.Coletor);
        Assert.Equal(MeioDeIdentificacao.CodigoPessoal, gravada.Meio);
    }

    [Fact]
    public async Task O_codigo_errado_e_o_cpf_sem_codigo_levam_a_mesma_resposta()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);
        await DefinirOCodigoDoJoao(cenario);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 58));

        var errado = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "402718" }, Cancelamento)).Problema(422);
        var semCodigo = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "11144477735", codigo = "402719" }, Cancelamento)).Problema(422);
        var ninguem = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "39053344705", codigo = "402719" }, Cancelamento)).Problema(422);

        foreach (var problema in new[] { errado, semCodigo, ninguem })
        {
            Assert.EndsWith("#nao-identificado", problema.GetProperty("type").GetString(), StringComparison.Ordinal);
            Assert.Equal(QuiosqueRotas.NaoConfere, problema.GetProperty("detail").GetString());
        }

        Assert.Equal(3, (await cenario.Empresa.Registros.Operacoes(cenario.Obra, cancelamento: Cancelamento)).Count);
    }

    [Fact]
    public async Task No_quinto_erro_seguido_o_codigo_bloqueia_e_o_quiosque_diz_ate_que_horas_na_hora_da_obra()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);
        await DefinirOCodigoDoJoao(cenario);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 50));

        for (var erro = 1; erro <= 4; erro++)
        {
            await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "000001" }, Cancelamento)).Problema(422);
        }

        var quinto = await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "000001" }, Cancelamento);
        var bloqueio = await quinto.Problema(429);

        RelogioDeTeste.Acertar(Exemplos.Em(23, 8, 0));
        var certoNoBloqueio = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "402719" }, Cancelamento)).Problema(429);

        Assert.EndsWith("#codigo-bloqueado", bloqueio.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Equal("Erros demais em seguida: o código pessoal deste CPF volta a valer às 08:05. Até lá, marque pelo rosto, ou procure o RH.", bloqueio.GetProperty("detail").GetString());
        Assert.Equal("900", quinto.Headers.RetryAfter?.ToString());
        Assert.Equal(bloqueio.GetProperty("detail").GetString(), certoNoBloqueio.GetProperty("detail").GetString());

        RelogioDeTeste.Acertar(Exemplos.Em(23, 8, 5));
        Cenario.Esperar(HttpStatusCode.Created, await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "402719" }, Cancelamento));
    }

    [Fact]
    public async Task O_pedido_do_quiosque_e_estrito_o_cpf_confere_e_o_codigo_tem_seis_digitos()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);

        var cpf = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "529.982.247-26", codigo = "402719" }, Cancelamento)).Problema(422);
        var curto = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "4027" }, Cancelamento)).Problema(422);
        var hora = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "402719", marcadaEm = "2026-11-23T07:50:00-03:00" }, Cancelamento)).Problema(400);

        Assert.EndsWith("#regra-do-ponto", cpf.GetProperty("type").GetString(), StringComparison.Ordinal);
        Assert.Equal("O código pessoal tem 6 dígitos, só números.", curto.GetProperty("detail").GetString());
        Assert.EndsWith("#pedido-invalido", hora.GetProperty("type").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_quiosque_nao_le_o_ponto_de_ninguem_e_ninguem_mais_marca_como_quiosque()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);
        var obra = cenario.Obra;

        foreach (var rota in new[] { "/api/trabalhadores/52998224725", $"/api/estabelecimentos/{obra}", $"/api/estabelecimentos/{obra}/marcacoes/1/comprovante", "/api/biometria/termo", "/api/codigo-pessoal", "/api/meus-estabelecimentos" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await quiosque.GetAsync(rota, Cancelamento)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await quiosque.PostAsJsonAsync($"/api/estabelecimentos/{obra}/marcacoes", new { coletor = "DispositivoEletronico" }, Cancelamento)).StatusCode);

        // O trabalhador, o RH e o gestor não são quiosques.
        foreach (var pessoa in new[] { cenario.Joao, cenario.RhCliente, cenario.Gestor })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.GetAsync("/api/quiosque", Cancelamento)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await pessoa.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "402719" }, Cancelamento)).StatusCode);
        }
    }

    [Fact]
    public async Task O_token_do_quiosque_tem_a_empresa_o_estabelecimento_e_o_aparelho_e_nenhum_cpf()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var empresa = new Claim("empresa", cenario.Empresa.Id.ToString());
        var obra = new Claim("estabelecimento", cenario.Obra.ToString());
        var aparelho = new Claim("sub", "tablet-da-portaria");
        var papel = new Claim("role", "quiosque");

        var semAparelho = api.ComToken(ApiDeTestes.TokenDe(empresa, obra, papel));
        var semObra = api.ComToken(ApiDeTestes.TokenDe(empresa, aparelho, papel));
        var comCpf = api.ComToken(ApiDeTestes.TokenDe(empresa, obra, aparelho, papel, new Claim("cpf", "52998224725")));
        var tambemTrabalhador = api.ComToken(ApiDeTestes.TokenDe(empresa, obra, aparelho, papel, new Claim("role", "trabalhador"), new Claim("cpf", "52998224725")));

        foreach (var cliente in new[] { semAparelho, semObra, comCpf, tambemTrabalhador })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await cliente.GetAsync("/api/quiosque", Cancelamento)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await cliente.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "52998224725" }, Cancelamento)).StatusCode);
        }

        // O quiosque de uma obra que não é desta empresa não acha onde marcar.
        await (await api.Quiosque(cenario.Empresa.Id, Guid.CreateVersion7()).GetAsync("/api/quiosque", Cancelamento)).Problema(404);
    }

    /// <summary>O João define o código do exemplo no aplicativo, às 7h.</summary>
    private static async Task DefinirOCodigoDoJoao(Cenario cenario)
    {
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "402719" }, Cancelamento));
    }
}
