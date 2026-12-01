namespace PontoFacial.Api.Configuracao;

/// <summary>
/// O coletor não identificou o trabalhador: o código não confere, ou o rosto
/// não confirmou. A mensagem é a mesma para quem não tem código, quem não tem
/// o rosto cadastrado e quem errou, para o quiosque não dizer quem é quem
/// (ADR-0018).
/// </summary>
public sealed class NaoIdentificado : Exception
{
    public NaoIdentificado()
    {
    }

    public NaoIdentificado(string message)
        : base(message)
    {
    }

    public NaoIdentificado(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>O código pessoal está bloqueado pelos erros seguidos (ADR-0018).</summary>
public sealed class CodigoBloqueado : Exception
{
    public CodigoBloqueado()
    {
    }

    public CodigoBloqueado(string message)
        : base(message)
    {
    }

    public CodigoBloqueado(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Quanto falta para o código voltar a valer, para o cabeçalho Retry-After.</summary>
    public TimeSpan Falta { get; init; }
}

/// <summary>Provas de vida demais ao mesmo tempo: o servidor não abre outra até alguma terminar.</summary>
public sealed class MuitasProvasAoMesmoTempo : Exception
{
    public MuitasProvasAoMesmoTempo()
    {
    }

    public MuitasProvasAoMesmoTempo(string message)
        : base(message)
    {
    }

    public MuitasProvasAoMesmoTempo(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
