using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PontoFacial.Dominio.Testes;

namespace PontoFacial.Api.Testes;

/*
 * O código pessoal pela API (ADR-0018): o trabalhador define e troca; o RH
 * apaga o esquecido e não define nenhum.
 */
public sealed class CodigoPessoalPelaApiTests(ApiDeTestes api) : IClassFixture<ApiDeTestes>
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task O_trabalhador_define_o_codigo_e_ve_desde_quando_sem_ver_o_codigo()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));

        var antes = await (await cenario.Joao.GetAsync("/api/codigo-pessoal", Cancelamento)).Ler<JsonElement>();
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "402719" }, Cancelamento));
        var depois = await (await cenario.Joao.GetAsync("/api/codigo-pessoal", Cancelamento)).Ler<JsonElement>();

        Assert.False(antes.GetProperty("definido").GetBoolean());
        Assert.True(depois.GetProperty("definido").GetBoolean());
        Assert.Equal("2026-11-23T10:00+00:00", depois.GetProperty("definidoEm").GetString());
        Assert.Equal(JsonValueKind.Null, depois.GetProperty("bloqueadoAte").ValueKind);
        Assert.DoesNotContain("402719", depois.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_codigo_facil_de_adivinhar_e_recusado_com_o_motivo()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);

        var sequencia = await (await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "123456" }, Cancelamento)).Problema(422);
        var doCpf = await (await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "982247" }, Cancelamento)).Problema(422);
        var letras = await (await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "40a719" }, Cancelamento)).Problema(422);

        Assert.Equal("O código pessoal não pode ser uma sequência, como 123456 ou 654321.", sequencia.GetProperty("detail").GetString());
        Assert.Equal("O código pessoal não pode estar dentro do CPF: quem vê o CPF digitado o adivinharia.", doCpf.GetProperty("detail").GetString());
        Assert.Equal("O código pessoal tem 6 dígitos, só números.", letras.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task O_bloqueio_aparece_para_o_trabalhador_e_trocar_o_codigo_acaba_com_ele()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "402719" }, Cancelamento));

        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 50));

        for (var erro = 1; erro <= 5; erro++)
        {
            await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "000001" }, Cancelamento);
        }

        var bloqueado = await (await cenario.Joao.GetAsync("/api/codigo-pessoal", Cancelamento)).Ler<JsonElement>();
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "830516" }, Cancelamento));
        var trocado = await (await cenario.Joao.GetAsync("/api/codigo-pessoal", Cancelamento)).Ler<JsonElement>();

        Assert.Equal("2026-11-23T11:05+00:00", bloqueado.GetProperty("bloqueadoAte").GetString());
        Assert.Equal(JsonValueKind.Null, trocado.GetProperty("bloqueadoAte").ValueKind);
        Cenario.Esperar(HttpStatusCode.Created, await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = "830516" }, Cancelamento));
    }

    [Fact]
    public async Task O_rh_apaga_o_codigo_esquecido_mas_nao_define_e_o_trabalhador_nao_apaga()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "402719" }, Cancelamento));

        Assert.Equal(HttpStatusCode.Forbidden, (await cenario.RhCliente.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "830516" }, Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cenario.Joao.DeleteAsync("/api/trabalhadores/52998224725/codigo-pessoal", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cenario.Gestor.DeleteAsync("/api/trabalhadores/52998224725/codigo-pessoal", Cancelamento)).StatusCode);

        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.RhCliente.DeleteAsync("/api/trabalhadores/52998224725/codigo-pessoal", Cancelamento));
        var deNovo = await (await cenario.RhCliente.DeleteAsync("/api/trabalhadores/52998224725/codigo-pessoal", Cancelamento)).Problema(404);
        var situacao = await (await cenario.Joao.GetAsync("/api/codigo-pessoal", Cancelamento)).Ler<JsonElement>();

        Assert.Equal("O trabalhador 529.982.247-25 não tem código pessoal.", deNovo.GetProperty("detail").GetString());
        Assert.False(situacao.GetProperty("definido").GetBoolean());
    }
}
