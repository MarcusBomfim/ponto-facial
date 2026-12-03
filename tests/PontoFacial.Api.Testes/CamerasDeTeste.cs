using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Testes.Biometria.Vivacidade;
using PontoFacial.Persistencia.Testes.Biometria;
using PontoFacial.Rosto;

namespace PontoFacial.Api.Testes;

/// <summary>O fim da prova, segurado pelo teste: a cabeça volta de frente, mas só dá o rosto do fim quando o teste libera.</summary>
internal sealed class FimSegurado
{
    public bool Liberado { get; set; }
}

/// <summary>Quem está diante da câmera de teste.</summary>
/// <param name="Rosto">O vetor que o reconhecedor tiraria do rosto.</param>
/// <param name="Foto">Uma foto plana no lugar da cabeça: gira como ela, mas o nariz desenhado não sai do plano.</param>
/// <param name="Parado">Não mexe, como um retrato parado.</param>
/// <param name="Fim">Se dado, o quadro que termina a prova só vem quando o teste o libera.</param>
internal sealed record DianteDaCamera(ModeloFacial Rosto, bool Foto = false, bool Parado = false, FimSegurado? Fim = null)
{
    public static DianteDaCamera Joao { get; } = new(Rostos.JoaoNaPortaria);

    public static DianteDaCamera Maria { get; } = new(Rostos.CapturasDaMaria[0]);
}

/// <summary>
/// A câmera dos testes da API: em vez de achar o rosto na imagem, uma cabeça
/// de teste segue o que a prova pede, e a sessão do domínio julga de
/// verdade. O resto — a API, a base de tempo, a identificação, a fila, o
/// banco — é o de verdade. O rosto de verdade na câmera é testado na Parte 3
/// e nos testes do aplicativo, com a câmera do navegador.
/// </summary>
/// <remarks>
/// Quem está diante da câmera é escolhido por teste, como a hora: o valor
/// segue o fluxo assíncrono do teste até a API.
/// </remarks>
internal sealed class CamerasDeTeste : IFabricaDeProvas
{
    private static readonly AsyncLocal<DianteDaCamera?> Quem = new();

    /// <summary>Põe alguém diante da câmera. Chame no próprio método do teste.</summary>
    public static void Diante(DianteDaCamera quem) => Quem.Value = quem;

    public IProvaNaCamera Nova(Desafio desafio) => new Prova(desafio, Quem.Value ?? DianteDaCamera.Joao);

    /// <summary>Um quadro que passa por JPEG: a câmera de teste só confere o começo do arquivo.</summary>
    public static byte[] Quadro { get; } = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];

    private sealed class Prova(Desafio desafio, DianteDaCamera quem) : IProvaNaCamera
    {
        private SessaoDaProvaDeVida? _sessao;

        private Movimento _rumo;

        private double _fracao;

        public string? Instrucao => _sessao is null ? Instrucoes.OlheParaACamera : _sessao.Instrucao;

        public string? Aviso => _sessao?.Aviso;

        public Movimento? MovimentoPedido => _sessao?.MovimentoPedido;

        public ProvaDeVida? Resultado => _sessao?.Resultado;

        public bool Processar(ReadOnlyMemory<byte> quadro, DateTimeOffset em)
        {
            if (quadro.Length < 2 || quadro.Span[0] != 0xFF || quadro.Span[1] != 0xD8)
            {
                return false;
            }

            var pontos = quem.Foto ? Cenas.Foto : Cenas.Cabeca;

            if (_sessao is null)
            {
                _sessao = SessaoDaProvaDeVida.Iniciar(desafio, LimiaresCalibrados.ProvaDeVidaNaLfw, LimiaresCalibrados.SFaceNaLfw, new QuadroDaCamera(em, Cenas.Ver(pontos), quem.Rosto));

                return true;
            }

            // Na retomada, a cabeça volta de frente de uma vez, com o rosto.
            if (_sessao.Retomando)
            {
                _fracao = 0;
                _sessao.Registrar(new QuadroDaCamera(em, Cenas.Ver(pontos), quem.Rosto));

                return true;
            }

            // Vai na direção do movimento pedido, um quinto por quadro, e volta quando a tela manda voltar.
            if (!quem.Parado)
            {
                if (_sessao.MovimentoPedido is { } pedido)
                {
                    _rumo = pedido;
                    _fracao = Math.Min(1, _fracao + 0.2);
                }
                else
                {
                    _fracao = Math.Max(0, _fracao - 0.2);
                }
            }

            var (giro, inclinacao) = Cenas.Obedecendo(_rumo);
            var terminar = _sessao.PedeModelo && (quem.Fim?.Liberado ?? true);
            _sessao.Registrar(new QuadroDaCamera(em, Cenas.Ver(pontos, giro * _fracao, inclinacao * _fracao), terminar ? quem.Rosto : null));

            return true;
        }
    }
}
