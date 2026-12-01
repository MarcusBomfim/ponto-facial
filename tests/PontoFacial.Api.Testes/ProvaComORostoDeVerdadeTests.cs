using System.Net.Http.Json;
using System.Text.Json;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Testes;
using PontoFacial.Persistencia.Testes;
using SkiaSharp;

namespace PontoFacial.Api.Testes;

/// <summary>A API com o reconhecedor de verdade: o YuNet, o acompanhamento dos pontos e o SFace, sobre os JPEGs que chegam.</summary>
public sealed class ApiComORostoDeVerdade(BancoDeTestes banco) : ApiDeTestes(banco, cameraDeTeste: false);

/*
 * A prova de vida pela API com o rosto de verdade: os quadros são JPEGs, como
 * o aplicativo os manda. O retrato da NASA parado diante da câmera começa a
 * prova, porque está de frente, e esgota o tempo do primeiro movimento.
 */
public sealed class ProvaComORostoDeVerdadeTests(ApiComORostoDeVerdade api) : IClassFixture<ApiComORostoDeVerdade>
{
    [Fact]
    public async Task O_retrato_parado_diante_da_camera_comeca_a_prova_e_esgota_o_tempo()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);
        var retrato = Quadro(desenharRetrato: true);
        var parede = Quadro(desenharRetrato: false);
        var inicio = Exemplos.Em(23, 7, 58);

        RelogioDeTeste.Acertar(inicio);
        var aberta = await (await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "52998224725" }, TestContext.Current.CancellationToken)).Ler<JsonElement>();
        var quadros = aberta.GetProperty("quadros").GetString()!;

        // A parede, sem ninguém: a prova não começa, e o aviso diz por quê.
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(140));
        var vazia = await (await quiosque.PostAsync(quadros, ProvasNaApi.Formulario([100], parede), TestContext.Current.CancellationToken)).Ler<JsonElement>();

        // O retrato: a prova começa e pede o primeiro movimento.
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(240));
        var comecou = await (await quiosque.PostAsync(quadros, ProvasNaApi.Formulario([200], retrato), TestContext.Current.CancellationToken)).Ler<JsonElement>();

        var estado = comecou;
        var em = 200L;

        while (estado.GetProperty("situacao").GetString() == "EmAndamento")
        {
            Assert.True(em < 10_000, "A prova do retrato parado não terminou.");

            long[] lote = [em + 100, em + 200, em + 300, em + 400, em + 500];
            em = lote[^1];
            RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(em + 40));
            estado = await (await quiosque.PostAsync(quadros, ProvasNaApi.Formulario(lote, retrato), TestContext.Current.CancellationToken)).Ler<JsonElement>();
        }

        Assert.Equal(Instrucoes.OlheParaACamera, vazia.GetProperty("instrucao").GetString());
        Assert.Equal("Nenhum rosto na imagem. Olhe para a câmera, com o rosto inteiro aparecendo.", vazia.GetProperty("aviso").GetString());
        Assert.NotNull(comecou.GetProperty("movimento").GetString());
        Assert.Equal(JsonValueKind.Null, comecou.GetProperty("aviso").ValueKind);
        Assert.Equal("Recusada", estado.GetProperty("situacao").GetString());
        Assert.Equal(MensagensDaRecusa.Da(MotivoDaRecusa.TempoEsgotado), estado.GetProperty("mensagem").GetString());
        Assert.InRange(em, 6000, 7000);
        Assert.Equal(3, (await cenario.Empresa.Registros.Operacoes(cenario.Obra, cancelamento: TestContext.Current.CancellationToken)).Count);
    }

    /// <summary>Um quadro de 640×480 em JPEG, como o aplicativo manda: o retrato no meio, ou só a parede.</summary>
    private static byte[] Quadro(bool desenharRetrato)
    {
        using var quadro = new SKBitmap(640, 480);
        using (var tela = new SKCanvas(quadro))
        {
            tela.Clear(new SKColor(128, 128, 120));

            if (desenharRetrato)
            {
                using var retrato = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Imagens", "marcos-pontes.jpg"));
                var largura = retrato.Width * 400f / retrato.Height;
                using var imagem = SKImage.FromBitmap(retrato);
                tela.DrawImage(imagem, new SKRect((640 - largura) / 2, 40, ((640 - largura) / 2) + largura, 440), new SKSamplingOptions(SKFilterMode.Linear));
            }
        }

        using var dados = quadro.Encode(SKEncodedImageFormat.Jpeg, 80);

        return dados.ToArray();
    }
}
