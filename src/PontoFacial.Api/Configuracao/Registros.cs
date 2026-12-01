namespace PontoFacial.Api.Configuracao;

/// <summary>As mensagens de log da API, geradas pelo compilador: sem custo quando o nível está desligado.</summary>
internal static partial class Registros
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Sem Assinatura:Certificado: os documentos saem assinados por um certificado de desenvolvimento, que não vale para a fiscalização.")]
    public static partial void CertificadoDeDesenvolvimento(this ILogger log);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Conteúdo adulterado no banco: {Mensagem}")]
    public static partial void ConteudoAdulterado(this ILogger log, Exception erro, string mensagem);

    [LoggerMessage(Level = LogLevel.Information, Message = "Migrações aplicadas: {Migracoes}")]
    public static partial void MigracoesAplicadas(this ILogger log, string migracoes);

    /// <summary>O motivo vai para o log, sem o CPF, para o RH entender por que o rosto não marcou; a tela do quiosque não o diz.</summary>
    [LoggerMessage(Level = LogLevel.Information, Message = "A prova de vida passou, mas o rosto não identificou: {Motivo} (empresa {Empresa}, estabelecimento {Estabelecimento}).")]
    public static partial void RostoNaoIdentificou(this ILogger log, Guid empresa, Guid? estabelecimento, string motivo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rotas de desenvolvimento ligadas: /desenvolvimento emite tokens com a chave de desenvolvimento. Nunca fora do ambiente Development.")]
    public static partial void RotasDeDesenvolvimento(this ILogger log);
}
