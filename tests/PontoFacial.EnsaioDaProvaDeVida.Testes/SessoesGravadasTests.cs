using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Rosto;

namespace PontoFacial.EnsaioDaProvaDeVida.Testes;

/*
 * As sessões gravadas pela página de gravação (ADR-0022) são refeitas com o
 * tempo de cada quadro como o servidor o recebeu: a prova refeita vê os mesmos
 * intervalos da prova ao vivo. O retrato da NASA, parado, faz as vezes da
 * pessoa: começa a prova, por estar de frente, e esgota o tempo.
 */
public sealed class SessoesGravadasTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), $"sessoes-gravadas-{Guid.NewGuid():N}");

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    [Fact]
    public void A_sessao_e_refeita_com_o_tempo_de_cada_quadro_e_a_que_nao_terminou_fica_de_fora()
    {
        long[] seguidos = [.. Enumerable.Range(0, 70).Select(i => i * 100L)];
        long[] comBuraco = [.. seguidos.Select((tempo, i) => i < 10 ? tempo : tempo + 300)];

        Gravar("1-seguida", "luz de frente", seguidos);
        Gravar("2-com-buraco", "contraluz", comBuraco);

        // A que não terminou fica no meio: as seguintes ainda entram.
        Gravar("2-nao-terminou", "luz de frente", seguidos, comSessao: false);
        Gravar("3-sem-tempos", null, null);

        var refeitas = SessoesGravadas.Rodar(Retratos.Reconhecedor, Tentativa.ParaMedir, _pasta).ToList();

        Assert.Equal(["1-seguida", "2-com-buraco", "3-sem-tempos"], refeitas.Select(sessao => sessao.Nome));
        Assert.Equal(["luz de frente", "contraluz", null], refeitas.Select(sessao => sessao.Condicao));

        // A 10 por segundo no sessao.txt não haveria buraco: é o tempos.txt que o mostra.
        Assert.Equal(MotivoDaRecusa.TempoEsgotado, refeitas[0].Resultado!.Motivo);
        Assert.Equal(MotivoDaRecusa.QuadrosEspacados, refeitas[1].Resultado!.Motivo);
        Assert.Equal(MotivoDaRecusa.TempoEsgotado, refeitas[2].Resultado!.Motivo);
        Assert.Equal(Desafio.De([Movimento.Esquerda, Movimento.Cima, Movimento.Direita]).Movimentos, refeitas[0].Resultado!.Desafio.Movimentos);
    }

    [Fact]
    public void O_relatorio_conta_as_recusas_por_condicao_com_o_criterio_em_uso()
    {
        long[] seguidos = [.. Enumerable.Range(0, 70).Select(i => i * 100L)];
        Gravar("1", "luz de frente", seguidos);
        Gravar("2", "contraluz", seguidos);

        var refeitas = SessoesGravadas.Rodar(Retratos.Reconhecedor, Tentativa.ParaMedir, _pasta).ToList();
        var relatorio = RelatorioDasGenuinas.Escrever("gravacoes", new DateOnly(2026, 12, 1), LimiaresCalibrados.ProvaDeVidaNaLfw, refeitas);

        Assert.Contains("com 2 sessões da pasta `gravacoes`", relatorio, StringComparison.Ordinal);
        Assert.Contains("**BPCER de 100,00%**: 2 recusadas em 2 sessões", relatorio, StringComparison.Ordinal);
        Assert.Contains("| contraluz | 1 | 1 | 100,00% |", relatorio, StringComparison.Ordinal);
        Assert.Contains("| 0 | 2 | 0 | 0 | 0 | 0 |", relatorio, StringComparison.Ordinal);
        Assert.Contains("| 1 | luz de frente | esquerda, cima, direita | recusada: tempo esgotado | — | — |", relatorio, StringComparison.Ordinal);
    }

    [Fact]
    public void Os_tempos_que_nao_batem_com_os_quadros_sao_recusados()
    {
        Gravar("1", null, [0, 100, 50]);
        Gravar("2", null, [0, 100]);

        var foraDeOrdem = Assert.Throws<InvalidDataException>(() => SessoesGravadas.Rodar(Retratos.Reconhecedor, Tentativa.ParaMedir, _pasta).ToList());

        Assert.Contains("um tempo por quadro, sempre crescendo", foraDeOrdem.Message, StringComparison.Ordinal);
    }

    /// <summary>Uma sessão com o retrato parado em cada quadro, o desafio esquerda, cima, direita e, se dados, os tempos.</summary>
    private void Gravar(string nome, string? condicao, long[]? tempos, bool comSessao = true)
    {
        var pasta = Directory.CreateDirectory(Path.Combine(_pasta, nome)).FullName;
        var retrato = Path.Combine(AppContext.BaseDirectory, "Imagens", "marcos-pontes.jpg");

        for (var i = 0; i < (tempos?.Length ?? 70); i++)
        {
            File.Copy(retrato, Path.Combine(pasta, $"{i:D4}.jpg"));
        }

        if (tempos is not null)
        {
            File.WriteAllLines(Path.Combine(pasta, "tempos.txt"), tempos.Select(tempo => tempo.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (comSessao)
        {
            File.WriteAllText(
                Path.Combine(pasta, "sessao.txt"),
                $"desafio=Esquerda,Cima,Direita\nquadros-por-segundo=10\n{(condicao is null ? string.Empty : $"condicao={condicao}\n")}resultado=Recusada\n");
        }
    }
}
