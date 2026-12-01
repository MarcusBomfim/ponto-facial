using PontoFacial.Api.Testes;
using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Rosto;
using SkiaSharp;

namespace PontoFacial.Api.Ensaio;

/// <summary>
/// A câmera do ensaio, que o teste escolhe: a cabeça de teste, que segue o
/// que a prova pede, ou o reconhecedor de verdade, que vê o que o Chrome
/// manda. Com a de teste, o navegador manda quadros de verdade, e a cabeça
/// responde por eles; com a de verdade, o retrato parado é recusado.
/// </summary>
internal sealed class CameraDoEnsaio(IServiceProvider servicos) : IFabricaDeProvas
{
    private readonly CamerasDeTeste _deTeste = new();

    private volatile bool _deVerdade;

    public void Escolher(string camera) => _deVerdade = camera switch
    {
        "teste" => false,
        "rosto" => true,
        _ => throw new BadHttpRequestException("A câmera do ensaio é \"teste\" ou \"rosto\"."),
    };

    public IProvaNaCamera Nova(Desafio desafio) =>
        _deVerdade
            ? new ProvasPeloReconhecedor(servicos.GetRequiredService<ReconhecedorFacial>(), LimiaresCalibrados.ProvaDeVidaNaLfw).Nova(desafio)
            : _deTeste.Nova(desafio);
}

/// <summary>
/// O retrato da NASA num vídeo Y4M de 640×480, o formato que a câmera falsa
/// do Chrome lê: o mesmo quadro, parado, que o Chrome repete.
/// </summary>
internal static class VideoDoRetrato
{
    private const int Largura = 640;

    private const int Altura = 480;

    public static byte[] EmY4m()
    {
        using var quadro = new SKBitmap(new SKImageInfo(Largura, Altura, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using (var tela = new SKCanvas(quadro))
        {
            tela.Clear(new SKColor(128, 128, 120));
            using var retrato = SKBitmap.Decode(Path.Combine(AppContext.BaseDirectory, "Imagens", "marcos-pontes.jpg"));
            var largura = retrato.Width * 400f / retrato.Height;
            using var imagem = SKImage.FromBitmap(retrato);
            tela.DrawImage(imagem, new SKRect((Largura - largura) / 2, 40, ((Largura - largura) / 2) + largura, 440), new SKSamplingOptions(SKFilterMode.Linear));
        }

        var i420 = EmI420(quadro.GetPixelSpan());
        using var video = new MemoryStream();
        video.Write("YUV4MPEG2 W640 H480 F15:1 Ip A1:1 C420jpeg\n"u8);

        // Dois quadros iguais: o Chrome repete o arquivo, e o retrato fica parado.
        for (var i = 0; i < 2; i++)
        {
            video.Write("FRAME\n"u8);
            video.Write(i420);
        }

        return video.ToArray();
    }

    /// <summary>De RGBA para o I420 do vídeo: o brilho de cada pixel e as cores de cada bloco de 2×2, pela BT.601.</summary>
    private static byte[] EmI420(ReadOnlySpan<byte> rgba)
    {
        var y = new byte[Largura * Altura];
        var u = new byte[Largura * Altura / 4];
        var v = new byte[Largura * Altura / 4];

        for (var linha = 0; linha < Altura; linha++)
        {
            for (var coluna = 0; coluna < Largura; coluna++)
            {
                var p = ((linha * Largura) + coluna) * 4;
                double r = rgba[p], g = rgba[p + 1], b = rgba[p + 2];
                y[(linha * Largura) + coluna] = Byte(16 + (0.257 * r) + (0.504 * g) + (0.098 * b));

                if (linha % 2 == 0 && coluna % 2 == 0)
                {
                    var c = ((linha / 2) * (Largura / 2)) + (coluna / 2);
                    u[c] = Byte(128 - (0.148 * r) - (0.291 * g) + (0.439 * b));
                    v[c] = Byte(128 + (0.439 * r) - (0.368 * g) - (0.071 * b));
                }
            }
        }

        return [.. y, .. u, .. v];
    }

    private static byte Byte(double valor) => (byte)Math.Clamp(Math.Round(valor), 0, 255);
}
