using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using PontoFacial.Dominio.Testes;

namespace PontoFacial.Api.Testes;

/// <summary>O que os testes da prova de vida repetem: abrir a prova, mandar os quadros, autorizar e cadastrar o João.</summary>
internal static class ProvasNaApi
{
    /// <summary>
    /// Abre a prova no instante dado e manda os quadros de 100 em 100 ms, em
    /// lotes, com o relógio do teste andando junto, até a prova terminar.
    /// </summary>
    /// <param name="abertura">A rota que abre a prova: a do ponto, ou a da gravação do ensaio.</param>
    public static async Task<JsonElement> Fazer(HttpClient cliente, object pedido, DateTimeOffset inicio, int porLote = 5, byte[]? imagem = null, string abertura = "/api/provas-de-vida")
    {
        RelogioDeTeste.Acertar(inicio);
        var estado = await (await cliente.PostAsJsonAsync(abertura, pedido, TestContext.Current.CancellationToken)).Ler<JsonElement>();
        var quadros = estado.GetProperty("quadros").GetString()!;
        var em = 0L;

        while (estado.GetProperty("situacao").GetString() == "EmAndamento")
        {
            Assert.True(em < 60_000, "A prova não terminou em um minuto de quadros.");

            long[] lote = [.. Enumerable.Range(1, porLote).Select(i => em + (i * 100L))];
            em = lote[^1];
            RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(em + 40));
            estado = await (await cliente.PostAsync(quadros, Formulario(lote, imagem), TestContext.Current.CancellationToken)).Ler<JsonElement>();
        }

        return estado;
    }

    /// <summary>Os quadros no formulário que o aplicativo manda: um "quadro" e um "em" para cada um.</summary>
    public static MultipartFormDataContent Formulario(IEnumerable<long> tempos, byte[]? imagem = null)
    {
        var formulario = new MultipartFormDataContent();

        foreach (var em in tempos)
        {
            var arquivo = new ByteArrayContent(imagem ?? CamerasDeTeste.Quadro);
            arquivo.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            formulario.Add(arquivo, "quadro", $"quadro-{em}.jpg");
            formulario.Add(new StringContent(em.ToString(CultureInfo.InvariantCulture)), "em");
        }

        return formulario;
    }

    /// <summary>O trabalhador lê o termo e autoriza, às 7h do dia 23.</summary>
    public static async Task Autorizar(HttpClient trabalhador)
    {
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));
        var termo = await (await trabalhador.GetAsync("/api/biometria/termo", TestContext.Current.CancellationToken)).Ler<JsonElement>();
        Cenario.Esperar(
            HttpStatusCode.Created,
            await trabalhador.PostAsJsonAsync("/api/biometria/autorizacao", new { hashDoTermo = termo.GetProperty("hash").GetString() }, TestContext.Current.CancellationToken));
    }

    /// <summary>O João autoriza e cadastra o rosto pelas duas provas de vida, às 7h10.</summary>
    public static async Task CadastrarOJoao(Cenario cenario)
    {
        await Autorizar(cenario.Joao);
        var cadastro = await Fazer(cenario.Joao, new { finalidade = "Cadastro" }, Exemplos.Em(23, 7, 10));
        Assert.Equal("Concluida", cadastro.GetProperty("situacao").GetString());
    }
}
