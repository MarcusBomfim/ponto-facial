using System.Globalization;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Rosto;

namespace PontoFacial.EnsaioDaProvaDeVida;

/// <summary>Uma sessão gravada, refeita pela prova de vida: o nome da pasta, a condição anotada e o resultado; nada quando ela nem começou.</summary>
internal sealed record SessaoRefeita(string Nome, string? Condicao, ProvaDeVida? Resultado);

/// <summary>
/// Sessões gravadas com gente de verdade, como apresentações genuínas: uma
/// pasta por sessão, com os quadros numerados (JPEG ou PNG) e um
/// <c>sessao.txt</c> que diz o desafio que a pessoa seguiu e a taxa da
/// câmera:
/// <code>
/// desafio=Esquerda,Cima,Direita
/// quadros-por-segundo=30
/// condicao=contraluz, com óculos
/// </code>
/// </summary>
/// <remarks>
/// As sessões gravadas pela página de gravação da API (ADR-0022) trazem
/// também um <c>tempos.txt</c>, com o tempo de cada quadro em milissegundos
/// desde o primeiro, como o servidor os recebeu. Com ele, a prova refeita vê
/// os mesmos intervalos da prova ao vivo, com os quadros que a câmera
/// atrasou; sem ele, os quadros vêm na taxa do <c>sessao.txt</c>. A pasta sem
/// <c>sessao.txt</c> é de uma gravação que não terminou, e fica de fora.
/// </remarks>
internal static class SessoesGravadas
{
    private static readonly string[] Extensoes = [".jpg", ".jpeg", ".png"];

    /// <summary>Cada sessão da pasta e o resultado da prova de vida nela.</summary>
    public static IEnumerable<SessaoRefeita> Rodar(ReconhecedorFacial reconhecedor, CriterioDaProvaDeVida criterio, string pasta)
    {
        foreach (var sessao in Directory.GetDirectories(pasta).Order(StringComparer.Ordinal))
        {
            var descricao = Path.Combine(sessao, "sessao.txt");

            if (!File.Exists(descricao))
            {
                continue;
            }

            var (desafio, quadrosPorSegundo, condicao) = LerSessao(descricao);
            var quadros = Directory.GetFiles(sessao)
                .Where(arquivo => Extensoes.Contains(Path.GetExtension(arquivo).ToLowerInvariant()))
                .Order(StringComparer.Ordinal)
                .ToArray();
            var tempos = LerTempos(Path.Combine(sessao, "tempos.txt"), quadros.Length);
            var camera = new ProvaDeVidaNaCamera(reconhecedor, desafio, criterio);
            var comeco = Tentativa.Instante(0);

            for (var numero = 0; numero < quadros.Length; numero++)
            {
                if (!Imagem.TentarDecodificar(File.ReadAllBytes(quadros[numero]), out var imagem))
                {
                    throw new InvalidDataException($"{quadros[numero]} não é imagem.");
                }

                var tempo = tempos is null ? TimeSpan.FromSeconds(numero / quadrosPorSegundo) : TimeSpan.FromMilliseconds(tempos[numero]);
                camera.Processar(imagem!, comeco + tempo);

                if (camera.Terminou)
                {
                    break;
                }
            }

            yield return new SessaoRefeita(Path.GetFileName(sessao), condicao, camera.Resultado);
        }
    }

    private static (Desafio Desafio, double QuadrosPorSegundo, string? Condicao) LerSessao(string arquivo)
    {
        var campos = File.ReadAllLines(arquivo)
            .Where(linha => linha.Contains('=', StringComparison.Ordinal))
            .Select(linha => linha.Split('=', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(par => par[0], par => par[1], StringComparer.OrdinalIgnoreCase);

        var movimentos = campos["desafio"]
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(nome => Enum.Parse<Movimento>(nome, ignoreCase: true))
            .ToList();

        return (
            Desafio.De(movimentos),
            double.Parse(campos["quadros-por-segundo"], CultureInfo.InvariantCulture),
            campos.TryGetValue("condicao", out var condicao) && condicao.Length > 0 ? condicao : null);
    }

    /// <summary>Os tempos de cada quadro, se a sessão os gravou: um por quadro, sempre crescendo.</summary>
    private static long[]? LerTempos(string arquivo, int quadros)
    {
        if (!File.Exists(arquivo))
        {
            return null;
        }

        var tempos = File.ReadAllLines(arquivo)
            .Where(linha => linha.Length > 0)
            .Select(linha => long.Parse(linha, NumberStyles.None, CultureInfo.InvariantCulture))
            .ToArray();

        if (tempos.Length != quadros || tempos.Zip(tempos.Skip(1)).Any(par => par.Second <= par.First))
        {
            throw new InvalidDataException($"{arquivo} tem de ter um tempo por quadro, sempre crescendo: tem {tempos.Length} para {quadros} quadros.");
        }

        return tempos;
    }
}
