using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Rosto;

namespace PontoFacial.Api.Vivacidade;

/// <summary>
/// A prova de vida do lado do servidor: recebe os quadros que a câmera do
/// aparelho mandou e diz em que pé está (ADR-0020).
/// </summary>
internal interface IProvaNaCamera
{
    /// <summary>O que a tela mostra agora; nada quando terminou.</summary>
    string? Instrucao { get; }

    /// <summary>Antes de começar, por que o último quadro não serviu.</summary>
    string? Aviso { get; }

    /// <summary>O movimento pedido agora, para a tela mostrar a seta.</summary>
    Movimento? MovimentoPedido { get; }

    ProvaDeVida? Resultado { get; }

    /// <summary>Processa um quadro, na ordem em que a câmera o tirou.</summary>
    /// <returns>Se o quadro era uma imagem legível.</returns>
    bool Processar(ReadOnlyMemory<byte> quadro, DateTimeOffset em);
}

/// <summary>Uma prova nova para cada desafio sorteado.</summary>
internal interface IFabricaDeProvas
{
    IProvaNaCamera Nova(Desafio desafio);
}

/// <summary>A prova com o reconhecedor de verdade: o YuNet, o acompanhamento dos pontos e o SFace (Partes 2 e 3).</summary>
internal sealed class ProvasPeloReconhecedor(ReconhecedorFacial reconhecedor, CriterioDaProvaDeVida criterio) : IFabricaDeProvas
{
    public IProvaNaCamera Nova(Desafio desafio) => new Prova(new ProvaDeVidaNaCamera(reconhecedor, desafio, criterio));

    private sealed class Prova(ProvaDeVidaNaCamera prova) : IProvaNaCamera
    {
        public string? Instrucao => prova.Instrucao;

        public string? Aviso => prova.Aviso;

        public Movimento? MovimentoPedido => prova.MovimentoPedido;

        public ProvaDeVida? Resultado => prova.Resultado;

        public bool Processar(ReadOnlyMemory<byte> quadro, DateTimeOffset em)
        {
            if (!Imagem.TentarDecodificar(quadro.Span, out var imagem))
            {
                return false;
            }

            prova.Processar(imagem!, em);

            return true;
        }
    }
}
