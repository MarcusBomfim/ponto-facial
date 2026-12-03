using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Comum;
using PontoFacial.Dominio.Testes;
using PontoFacial.Persistencia;
using PontoFacial.Persistencia.Testes;

namespace PontoFacial.Api.Testes;

/// <summary>A API de desenvolvimento com a gravação do ensaio ligada, numa pasta temporária, fora do repositório.</summary>
public sealed class ApiComGravacao(BancoDeTestes banco) : ApiDeTestes(banco, cameraDeTeste: true, Pasta)
{
    public static readonly string Pasta = Path.Combine(Path.GetTempPath(), $"ponto-facial-gravacoes-{Guid.NewGuid():N}");
}

/*
 * A gravação das provas de vida para medir a falsa rejeição (ADR-0022): a
 * prova de verdade, com cada quadro, o tempo dele, o desafio, a condição e o
 * resultado gravados numa pasta fora do repositório. A câmera é a de teste;
 * a sessão do domínio julga de verdade.
 */
public sealed class GravacoesTests(ApiComGravacao api) : IClassFixture<ApiComGravacao>
{
    private const string Rota = "/desenvolvimento/gravacoes";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_prova_aprovada_fica_na_pasta_com_os_quadros_os_tempos_o_desafio_a_condicao_e_o_resultado()
    {
        CamerasDeTeste.Diante(DianteDaCamera.Joao);
        var cliente = api.SemToken();
        var antes = await (await cliente.GetAsync(Rota, Cancelamento)).Ler<JsonElement>();

        var estado = await ProvasNaApi.Fazer(cliente, new { condicao = "contraluz, com óculos" }, Exemplos.Em(23, 9, 0), abertura: Rota);

        var resultado = estado.GetProperty("resultado");
        var pasta = Path.Combine(ApiComGravacao.Pasta, resultado.GetProperty("sessao").GetString()!);
        var quadros = Directory.GetFiles(pasta, "*.jpg").Order(StringComparer.Ordinal).ToArray();
        var tempos = await File.ReadAllLinesAsync(Path.Combine(pasta, "tempos.txt"), Cancelamento);
        var sessao = (await File.ReadAllLinesAsync(Path.Combine(pasta, "sessao.txt"), Cancelamento)).ToDictionary(linha => linha.Split('=')[0], linha => linha.Split('=', 2)[1]);
        var depois = await (await cliente.GetAsync(Rota, Cancelamento)).Ler<JsonElement>();

        Assert.Equal("Concluida", estado.GetProperty("situacao").GetString());
        Assert.True(resultado.GetProperty("aprovada").GetBoolean());
        Assert.Equal(3, resultado.GetProperty("movimentos").GetArrayLength());
        Assert.True(resultado.GetProperty("menorRelevo").GetDouble() > 0.157);

        // Cada quadro como chegou, com o tempo dele desde o primeiro, de 100 em 100 ms.
        Assert.All(quadros, quadro => Assert.Equal(CamerasDeTeste.Quadro, File.ReadAllBytes(quadro)));
        Assert.Equal(quadros.Length, tempos.Length);
        Assert.Equal(["0", "100", "200"], tempos.Take(3));
        Assert.Equal(3, sessao["desafio"].Split(',').Length);
        Assert.Equal("10", sessao["quadros-por-segundo"]);
        Assert.Equal("contraluz, com óculos", sessao["condicao"]);
        Assert.Equal("Aprovada", sessao["resultado"]);
        Assert.Equal(antes.GetProperty("gravadas").GetInt32() + 1, depois.GetProperty("gravadas").GetInt32());
        Assert.Equal(antes.GetProperty("aprovadas").GetInt32() + 1, depois.GetProperty("aprovadas").GetInt32());
        Assert.Equal(Path.GetFullPath(ApiComGravacao.Pasta), depois.GetProperty("pasta").GetString());
    }

    [Fact]
    public async Task A_prova_recusada_tambem_fica_e_diz_por_que()
    {
        CamerasDeTeste.Diante(DianteDaCamera.Joao with { Parado = true });

        var estado = await ProvasNaApi.Fazer(api.SemToken(), new { condicao = "pouca luz" }, Exemplos.Em(23, 9, 5), abertura: Rota);

        var resultado = estado.GetProperty("resultado");
        var sessao = await File.ReadAllTextAsync(Path.Combine(ApiComGravacao.Pasta, resultado.GetProperty("sessao").GetString()!, "sessao.txt"), Cancelamento);

        Assert.Equal("Recusada", estado.GetProperty("situacao").GetString());
        Assert.False(resultado.GetProperty("aprovada").GetBoolean());
        Assert.Equal("TempoEsgotado", resultado.GetProperty("motivo").GetString());
        Assert.Contains("resultado=Recusada\nmotivo=TempoEsgotado\n", sessao, StringComparison.Ordinal);
        Assert.EndsWith("retomadas=0\n", sessao, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_prova_cancelada_ou_trocada_por_outra_sai_da_pasta()
    {
        var cliente = api.SemToken();
        RelogioDeTeste.Acertar(Exemplos.Em(23, 9, 10));

        var cancelada = await (await cliente.PostAsJsonAsync(Rota, new { condicao = "luz de frente" }, Cancelamento)).Ler<JsonElement>();
        var pastasAntes = Directory.GetDirectories(ApiComGravacao.Pasta).Length;
        Cenario.Esperar(HttpStatusCode.NoContent, await cliente.DeleteAsync($"{Rota}/{cancelada.GetProperty("id").GetGuid()}", Cancelamento));
        var trocada = await (await cliente.PostAsJsonAsync(Rota, new { condicao = "luz de frente" }, Cancelamento)).Ler<JsonElement>();
        await (await cliente.PostAsJsonAsync(Rota, new { condicao = "luz de frente" }, Cancelamento)).Ler<JsonElement>();

        Assert.Equal(pastasAntes - 1 + 1, Directory.GetDirectories(ApiComGravacao.Pasta).Length);
        await (await cliente.PostAsync(trocada.GetProperty("quadros").GetString(), ProvasNaApi.Formulario([100]), Cancelamento)).Problema(404);
    }

    [Fact]
    public async Task A_condicao_e_um_texto_curto_numa_linha_so()
    {
        var cliente = api.SemToken();

        var longa = await (await cliente.PostAsJsonAsync(Rota, new { condicao = new string('a', 101) }, Cancelamento)).Problema(422);
        var duasLinhas = await (await cliente.PostAsJsonAsync(Rota, new { condicao = "luz\nresultado=Aprovada" }, Cancelamento)).Problema(422);

        Assert.Equal("A condição é um texto curto, de até 100 caracteres, numa linha só.", longa.GetProperty("detail").GetString());
        Assert.Equal(longa.GetProperty("detail").GetString(), duasLinhas.GetProperty("detail").GetString());
    }

    [Fact]
    public void A_pasta_dentro_do_repositorio_e_recusada_e_sem_pasta_a_gravacao_fica_desligada()
    {
        var repositorio = new DirectoryInfo(AppContext.BaseDirectory);

        while (!File.Exists(Path.Combine(repositorio.FullName, "PontoFacial.slnx")))
        {
            repositorio = repositorio.Parent!;
        }

        GravacoesDeProvas Com(string? pasta) =>
            new(new CamerasDeTeste(), TimeProvider.System, new ConfigurationBuilder().AddInMemoryCollection([new(GravacoesDeProvas.ChaveDaPasta, pasta)]).Build());

        var dentro = Assert.Throws<ExcecaoDeDominio>(() => Com(Path.Combine(repositorio.FullName, "docs", "gravacoes")).Pasta());
        var desligada = Assert.Throws<NaoEncontrado>(() => Com(null).Pasta());

        Assert.StartsWith($"A pasta das gravações fica dentro do repositório {repositorio.FullName}", dentro.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(repositorio.FullName, "docs", "gravacoes")));
        Assert.Equal(GravacoesDeProvas.Desligada, desligada.Message);
    }
}

/*
 * Sem a pasta configurada, a rota responde que a gravação está desligada, e
 * diz como ligar.
 */
public sealed class GravacaoDesligadaTests(ApiDeTestes api) : IClassFixture<ApiDeTestes>
{
    [Fact]
    public async Task Sem_a_pasta_a_gravacao_diz_como_ligar()
    {
        var problema = await (await api.SemToken().GetAsync("/desenvolvimento/gravacoes", TestContext.Current.CancellationToken)).Problema(404);

        Assert.Equal(GravacoesDeProvas.Desligada, problema.GetProperty("detail").GetString());
    }
}
