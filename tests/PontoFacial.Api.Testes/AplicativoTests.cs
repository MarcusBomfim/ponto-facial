using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace PontoFacial.Api.Testes;

/*
 * O aplicativo servido pela API (ADR-0020): as páginas, os scripts sem
 * build, os cabeçalhos que só deixam rodar o código dele e abrir a câmera
 * para ele, e as rotas de desenvolvimento, que só existem em Development.
 */
public sealed partial class AplicativoTests(ApiDeTestes api) : IClassFixture<ApiDeTestes>
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/", "text/html")]
    [InlineData("/quiosque/", "text/html")]
    [InlineData("/meu-ponto/", "text/html")]
    [InlineData("/gravar/", "text/html")]
    [InlineData("/app/gravar.js", "text/javascript")]
    [InlineData("/app/quiosque.js", "text/javascript")]
    [InlineData("/app/meu-ponto.js", "text/javascript")]
    [InlineData("/app/camera.js", "text/javascript")]
    [InlineData("/app/estilo.css", "text/css")]
    [InlineData("/app/icone.svg", "image/svg+xml")]
    [InlineData("/manifest.webmanifest", "application/manifest+json")]
    public async Task As_paginas_e_os_scripts_saem_com_o_tipo_certo_e_os_cabecalhos_de_seguranca(string caminho, string tipo)
    {
        var resposta = await api.SemToken().GetAsync(caminho, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(tipo, resposta.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Configuracao.CabecalhosDeSeguranca.PoliticaDeConteudo, string.Join(' ', resposta.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("camera=(self), microphone=(), geolocation=(), payment=(), usb=(), display-capture=()", string.Join(' ', resposta.Headers.GetValues("Permissions-Policy")));
        Assert.Equal("nosniff", string.Join(' ', resposta.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", string.Join(' ', resposta.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("no-referrer", string.Join(' ', resposta.Headers.GetValues("Referrer-Policy")));
    }

    [Fact]
    public async Task A_politica_de_conteudo_so_deixa_rodar_o_codigo_do_proprio_aplicativo()
    {
        var politica = Configuracao.CabecalhosDeSeguranca.PoliticaDeConteudo;

        Assert.Contains("script-src 'self';", politica, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", politica, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", politica, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", politica, StringComparison.Ordinal);
        Assert.DoesNotContain("http", politica, StringComparison.Ordinal);

        // E as páginas cumprem: nenhum script, estilo ou evento escrito dentro do HTML, nada de outro site.
        var raiz = api.Servicos.GetRequiredService<IWebHostEnvironment>().WebRootPath;
        var paginas = Directory.GetFiles(raiz, "*.html", SearchOption.AllDirectories);

        Assert.Equal(4, paginas.Length);

        foreach (var pagina in paginas)
        {
            var html = await File.ReadAllTextAsync(pagina, Cancelamento);

            Assert.DoesNotMatch(ScriptSemArquivo(), html);
            Assert.DoesNotMatch(EventoNoHtml(), html);
            Assert.DoesNotContain("style=", html, StringComparison.Ordinal);
            Assert.DoesNotContain("<style", html, StringComparison.Ordinal);
            Assert.DoesNotContain("https://", html, StringComparison.Ordinal);
            Assert.Contains("<html lang=\"pt-BR\">", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task O_que_a_api_devolve_nao_fica_em_cache()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);

        var resposta = await cenario.Joao.GetAsync("/api/codigo-pessoal", Cancelamento);

        Assert.Equal("no-store", resposta.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Em_desenvolvimento_a_obra_de_exemplo_vem_com_os_acessos_e_o_codigo_do_joao()
    {
        var anonimo = api.SemToken();

        var ambiente = await (await anonimo.GetAsync("/desenvolvimento", Cancelamento)).Ler<JsonElement>();
        var obra = await (await anonimo.PostAsync("/desenvolvimento/obra-de-exemplo", null, Cancelamento)).Ler<JsonElement>();
        var tokens = obra.GetProperty("tokens");
        var quiosque = api.ComToken(tokens.GetProperty("quiosque").GetString()!);
        var joao = api.ComToken(tokens.GetProperty("joao").GetString()!);

        var onde = await (await quiosque.GetAsync("/api/quiosque", Cancelamento)).Ler<JsonElement>();
        var marcacao = await (await quiosque.PostAsJsonAsync("/api/quiosque/marcacoes", new { cpf = "52998224725", codigo = obra.GetProperty("codigoDoJoao").GetString() }, Cancelamento)).Ler<JsonElement>();
        var lugares = await (await joao.GetAsync("/api/meus-estabelecimentos", Cancelamento)).Ler<JsonElement>();

        Assert.Equal("Development", ambiente.GetProperty("ambiente").GetString());
        Assert.Equal(obra.GetProperty("obra").GetGuid(), onde.GetProperty("estabelecimento").GetGuid());
        Assert.Equal("João da Silva", marcacao.GetProperty("trabalhador").GetString());
        Assert.Equal(obra.GetProperty("obra").GetGuid(), Assert.Single(lugares.EnumerateArray()).GetProperty("id").GetGuid());

        foreach (var papel in new[] { "rh", "gestor", "maria" })
        {
            var cliente = api.ComToken(tokens.GetProperty(papel).GetString()!);
            Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync($"/api/estabelecimentos/{obra.GetProperty("obra").GetGuid()}", Cancelamento)).StatusCode);
        }
    }

    [Fact]
    public async Task Fora_de_desenvolvimento_as_rotas_de_desenvolvimento_nao_existem()
    {
        await using var producao = new EmProducao();
        var cliente = producao.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await cliente.GetAsync("/desenvolvimento", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await cliente.PostAsync("/desenvolvimento/obra-de-exemplo", null, Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/quiosque/", Cancelamento)).StatusCode);
    }

    [GeneratedRegex(@"<script(?![^>]*\ssrc=)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptSemArquivo();

    [GeneratedRegex(@"\son[a-z]+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex EventoNoHtml();

    /// <summary>A API no ambiente Production, só com a chave dos tokens: o resto dos segredos não é pedido por estas rotas.</summary>
    private sealed class EmProducao : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Autenticacao:Chave", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Banco:Conexao", "Host=localhost;Database=nao-usado");
        }
    }
}
