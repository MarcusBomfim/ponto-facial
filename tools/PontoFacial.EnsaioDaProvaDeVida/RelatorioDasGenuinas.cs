using System.Globalization;
using System.Text;
using PontoFacial.Dominio.Biometria.Calibracao;
using PontoFacial.Dominio.Biometria.Vivacidade;

namespace PontoFacial.EnsaioDaProvaDeVida;

/// <summary>
/// O relatório da falsa rejeição: as sessões gravadas com gente de verdade,
/// refeitas pela prova de vida com o critério em uso, sem o ensaio de ataques
/// (ADR-0022).
/// </summary>
internal static class RelatorioDasGenuinas
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>O relevo que o critério julga: o da prova que chegou ao fim; nada na que parou antes.</summary>
    public static double? RelevoJulgavel(ProvaDeVida? resultado) =>
        resultado is { MenorRelevo: { } relevo } && (resultado.Aprovada || resultado.Motivo == MotivoDaRecusa.SemRelevo) ? relevo : null;

    public static bool Aceita(CriterioDaProvaDeVida criterio, ProvaDeVida? resultado) =>
        RelevoJulgavel(resultado) is { } relevo && criterio.Aceita(relevo);

    public static string Escrever(string pasta, DateOnly data, CriterioDaProvaDeVida criterio, IReadOnlyList<SessaoRefeita> sessoes)
    {
        var texto = new StringBuilder();

        void Linha(FormattableString? linha = null) =>
            texto.Append(linha is null ? string.Empty : linha.ToString(PtBr)).Append('\n');

        string Situacao(ProvaDeVida? resultado) => resultado switch
        {
            null => "não começou",
            _ when Aceita(criterio, resultado) => "aceita",
            _ when RelevoJulgavel(resultado) is not null => "recusada: sem relevo",
            _ => $"recusada: {Motivo(resultado.Motivo)}",
        };

        var recusadas = sessoes.Count(sessao => !Aceita(criterio, sessao.Resultado));
        var bpcer = TaxaDeErro.De(recusadas, sessoes.Count);

        Linha($"# A falsa rejeição da prova de vida com gente de verdade");
        Linha();
        Linha($"Gerado por `tools/PontoFacial.EnsaioDaProvaDeVida --so-genuinas` em {data:yyyy-MM-dd}, com {Sessoes(sessoes.Count)} da pasta `{pasta}`. Os quadros não estão no repositório; só este relatório.");
        Linha();
        Linha($"Cada sessão foi gravada pela página de gravação da API (ADR-0022): os quadros como o servidor os recebeu, com o tempo de cada um, e o desafio sorteado. A prova é refeita aqui com o mesmo detector, o mesmo acompanhamento e o critério em uso: relevo mínimo **{criterio.RelevoMinimo:0.000}** ({criterio.Origem}).");
        Linha();
        Linha($"## O resultado");
        Linha();
        Linha($"**BPCER de {Relatorio.Taxa(bpcer)}**: {recusadas:N0} {(recusadas == 1 ? "recusada" : "recusadas")} em {Sessoes(sessoes.Count)}, com intervalo de 95% de {Relatorio.Intervalo(bpcer)}. O BPCER é a fração das apresentações de gente de verdade que a prova de vida recusou (ISO/IEC 30107-3).");
        Linha();
        Linha($"| Condição | Sessões | Recusadas | BPCER |");
        Linha($"|---|--:|--:|--:|");

        foreach (var grupo in sessoes.GroupBy(sessao => sessao.Condicao ?? "sem condição anotada").OrderBy(grupo => grupo.Key, StringComparer.Ordinal))
        {
            var desta = grupo.Count(sessao => !Aceita(criterio, sessao.Resultado));
            Linha($"| {grupo.Key} | {grupo.Count():N0} | {desta:N0} | {Relatorio.Taxa(TaxaDeErro.De(desta, grupo.Count()))} |");
        }

        Linha();
        var comRetomada = sessoes.Count(sessao => sessao.Resultado?.Retomadas > 0);
        var aceitasComRetomada = sessoes.Count(sessao => sessao.Resultado?.Retomadas > 0 && Aceita(criterio, sessao.Resultado));
        Linha($"{(comRetomada == 1 ? "Uma sessão retomou" : $"{comRetomada:N0} sessões retomaram")} a prova ao menos uma vez, e {aceitasComRetomada:N0} {(aceitasComRetomada == 1 ? "delas foi aceita" : "delas foram aceitas")}: o acompanhamento se perdeu ou a câmera travou, e a prova esperou o rosto de frente, conferido pelo vetor (ADR-0023). Sem a retomada, cada uma dessas seria recusada na hora.");
        Linha();
        Linha($"## Onde cada recusa parou");
        Linha();
        Linha($"| Não começou | Tempo esgotado | Lado errado | Rosto perdido | Câmera falhou | Sem relevo |");
        Linha($"|--:|--:|--:|--:|--:|--:|");
        int Contar(MotivoDaRecusa motivo) => sessoes.Count(sessao => sessao.Resultado?.Motivo == motivo && RelevoJulgavel(sessao.Resultado) is null);
        var semRelevo = sessoes.Count(sessao => RelevoJulgavel(sessao.Resultado) is not null && !Aceita(criterio, sessao.Resultado));
        Linha($"| {sessoes.Count(sessao => sessao.Resultado is null):N0} | {Contar(MotivoDaRecusa.TempoEsgotado):N0} | {Contar(MotivoDaRecusa.MovimentoTrocado):N0} | {Contar(MotivoDaRecusa.RostoPerdido):N0} | {Contar(MotivoDaRecusa.QuadrosEspacados):N0} | {semRelevo:N0} |");
        Linha();
        Linha($"## Sessão por sessão");
        Linha();
        Linha($"| Sessão | Condição | Desafio | Resultado | Retomadas | Menor relevo | Relevo de cada movimento |");
        Linha($"|---|---|---|---|--:|--:|---|");

        foreach (var (nome, condicao, resultado) in sessoes)
        {
            var desafio = resultado is null ? "—" : string.Join(", ", resultado.Desafio.Movimentos.Select(Movimento));
            var relevo = resultado?.MenorRelevo is { } valor ? valor.ToString("0.000", PtBr) : "—";
            var movimentos = resultado is null || resultado.Movimentos.Count == 0
                ? "—"
                : string.Join(", ", resultado.Movimentos.Select(feito => string.Create(PtBr, $"{Movimento(feito.Movimento)} {feito.Relevo:0.000}")));

            var retomadas = resultado is null ? "—" : resultado.Retomadas.ToString("N0", PtBr);

            Linha($"| {nome} | {condicao ?? "—"} | {desafio} | {Situacao(resultado)} | {retomadas} | {relevo} | {movimentos} |");
        }

        Linha();
        Linha($"## O que este ensaio não mede");
        Linha();
        Linha($"- **Outras pessoas.** As sessões são de quem as gravou. O relevo e o jeito de virar o rosto mudam de pessoa para pessoa, e a taxa de uma empresa pede o pessoal dela (ADR-0008).");
        Linha($"- **Poucas sessões dizem pouco.** Com zero recusas em N sessões, o BPCER verdadeiro ainda pode chegar ao limite de cima do intervalo de 95%.");
        Linha($"- **A câmera e a rede de cada lugar.** As sessões são da câmera e da rede de onde foram gravadas.");

        return texto.ToString();
    }

    private static string Sessoes(int quantas) => string.Create(PtBr, $"{quantas:N0} {(quantas == 1 ? "sessão" : "sessões")}");

    private static string Movimento(Movimento movimento) => movimento switch
    {
        Dominio.Biometria.Vivacidade.Movimento.Esquerda => "esquerda",
        Dominio.Biometria.Vivacidade.Movimento.Direita => "direita",
        Dominio.Biometria.Vivacidade.Movimento.Cima => "cima",
        _ => "baixo",
    };

    private static string Motivo(MotivoDaRecusa? motivo) => motivo switch
    {
        MotivoDaRecusa.TempoEsgotado => "tempo esgotado",
        MotivoDaRecusa.MovimentoTrocado => "lado errado",
        MotivoDaRecusa.RostoPerdido => "rosto perdido",
        MotivoDaRecusa.QuadrosEspacados => "câmera falhou",
        MotivoDaRecusa.SemRelevo => "sem relevo",
        _ => "sem motivo",
    };
}
