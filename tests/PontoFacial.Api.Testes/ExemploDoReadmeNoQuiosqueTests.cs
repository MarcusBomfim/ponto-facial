using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Testes;

namespace PontoFacial.Api.Testes;

/*
 * O exemplo do README, seção "O aplicativo": o João marca no quiosque da
 * obra pelo rosto e, noutra manhã igual, pelo código pessoal. A marcação é a
 * mesma linha do AFD pelos dois meios, com o mesmo hash (ADR-0002).
 */
public sealed class ExemploDoReadmeNoQuiosqueTests(ApiDeTestes api) : IClassFixture<ApiDeTestes>
{
    /// <summary>O hash da entrada do João às 7h58, NSR 4, no quiosque da obra: o do README.</summary>
    public const string HashDaEntrada = "122aa10f03d872cfcdfa7a9b0df48941e0cef34e91350bbaa722a827d5d6de7f";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pelo_rosto_o_quiosque_abre_a_prova_com_o_cpf_e_a_ultima_resposta_ja_e_a_marcacao()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.CadastrarOJoao(cenario);
        CamerasDeTeste.Diante(DianteDaCamera.Joao);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);

        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 58, 31));
        var aberta = await (await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "529.982.247-25" }, Cancelamento)).Ler<JsonElement>();
        var concluida = await ProvasNaApi.Fazer(quiosque, new { finalidade = "Marcacao", cpf = "529.982.247-25" }, Exemplos.Em(23, 7, 58, 31));
        var marcacao = concluida.GetProperty("marcacao");

        Assert.Equal("EmAndamento", aberta.GetProperty("situacao").GetString());
        Assert.Equal(Instrucoes.OlheParaACamera, aberta.GetProperty("instrucao").GetString());
        Assert.Matches("^/api/provas-de-vida/[0-9a-f-]{36}/quadros$", aberta.GetProperty("quadros").GetString());
        Assert.Equal(10, aberta.GetProperty("quadrosPorSegundo").GetInt32());
        Assert.Equal(640, aberta.GetProperty("ladoMaximo").GetInt32());

        Assert.Equal("Concluida", concluida.GetProperty("situacao").GetString());
        Assert.Equal("João da Silva", marcacao.GetProperty("trabalhador").GetString());
        Assert.Equal(4, marcacao.GetProperty("nsr").GetInt64());
        Assert.Equal("2026-11-23T07:58-03:00", marcacao.GetProperty("marcadaEm").GetString());
        Assert.Equal(HashDaEntrada, marcacao.GetProperty("hash").GetString());
    }

    [Fact]
    public async Task Pelo_codigo_a_marcacao_e_a_mesma_linha_com_o_mesmo_hash()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.PutAsJsonAsync("/api/codigo-pessoal", new { codigo = "402719" }, Cancelamento));

        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 58, 31));
        var marcacao = await (await api.Quiosque(cenario.Empresa.Id, cenario.Obra).PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "529.982.247-25", codigo = "402719" }, Cancelamento)).Ler<JsonElement>();

        Assert.Equal("João da Silva", marcacao.GetProperty("trabalhador").GetString());
        Assert.Equal(4, marcacao.GetProperty("nsr").GetInt64());
        Assert.Equal("2026-11-23T07:58-03:00", marcacao.GetProperty("marcadaEm").GetString());
        Assert.Equal(HashDaEntrada, marcacao.GetProperty("hash").GetString());
    }
}
