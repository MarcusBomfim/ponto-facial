using System.Net.Http.Json;
using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Testes;

namespace PontoFacial.Api.Testes;

/// <summary>A API com a memória de provas só para este teste: ele enche a memória.</summary>
public sealed class ApiSoParaAsProvas(PontoFacial.Persistencia.Testes.BancoDeTestes banco) : ApiDeTestes(banco);

/*
 * Cada prova ocupa processador enquanto dura. Acima do limite, a API não abre
 * outra até alguma terminar, e diz quando tentar de novo.
 */
public sealed class MuitasProvasTests(ApiSoParaAsProvas api) : IClassFixture<ApiSoParaAsProvas>
{
    [Fact]
    public async Task Acima_de_64_provas_ao_mesmo_tempo_a_api_pede_para_tentar_de_novo_em_5_segundos()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 9, 0));

        for (var i = 0; i < ProvasEmAndamento.MaximoAoMesmoTempo; i++)
        {
            var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra, $"tablet-{i}");
            Cenario.Esperar(System.Net.HttpStatusCode.Created, await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "52998224725" }, TestContext.Current.CancellationToken));
        }

        var demais = await api.Quiosque(cenario.Empresa.Id, cenario.Obra, "tablet-64").PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "52998224725" }, TestContext.Current.CancellationToken);
        var problema = await demais.Problema(503);

        Assert.Equal("5", demais.Headers.RetryAfter?.ToString());
        Assert.EndsWith("#muitas-provas-de-vida", problema.GetProperty("type").GetString(), StringComparison.Ordinal);

        // Vencidas as provas abertas — 15 segundos sem quadro —, há lugar de novo.
        RelogioDeTeste.Acertar(Exemplos.Em(23, 9, 0) + ProvasEmAndamento.MaximoSemQuadros + TimeSpan.FromSeconds(1));
        Cenario.Esperar(
            System.Net.HttpStatusCode.Created,
            await api.Quiosque(cenario.Empresa.Id, cenario.Obra, "tablet-64").PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "52998224725" }, TestContext.Current.CancellationToken));
    }
}
