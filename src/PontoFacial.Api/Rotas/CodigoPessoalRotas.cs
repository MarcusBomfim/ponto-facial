using System.Security.Claims;
using PontoFacial.Api.Configuracao;
using PontoFacial.Dominio.Cadastro;
using PontoFacial.Dominio.Documentos;
using PontoFacial.Persistencia;
using PontoFacial.Persistencia.Cadastro;

namespace PontoFacial.Api.Rotas;

/// <summary>
/// O código pessoal: o trabalhador o define e troca, e só ele o sabe; o RH
/// apaga o que ele esqueceu, e não define outro (ADR-0018).
/// </summary>
internal static class CodigoPessoalRotas
{
    public static void MapCodigoPessoal(this IEndpointRouteBuilder app)
    {
        var codigo = app.MapGroup("/api/codigo-pessoal").WithTags("Código pessoal").RequireAuthorization(Autenticacao.SoTrabalhador);

        codigo.MapGet(string.Empty, Situacao);
        codigo.MapPut(string.Empty, Definir);

        app.MapDelete("/api/trabalhadores/{cpf}/codigo-pessoal", Apagar).WithTags("Código pessoal").RequireAuthorization(Autenticacao.SoRh);
    }

    /// <summary>Se o trabalhador tem código, desde quando, e se está bloqueado; o código em si não sai de lugar nenhum.</summary>
    private static async Task<IResult> Situacao(ClaimsPrincipal usuario, BancoDoPonto banco, PimentaDoCodigo pimenta, TimeProvider relogio, CancellationToken cancelamento)
    {
        var situacao = await banco.Empresa(usuario).CodigosPessoais(pimenta).Situacao(usuario.Cpf(), cancelamento);

        if (situacao is null)
        {
            return TypedResults.Ok(new CodigoMostrado(false, null, null));
        }

        var bloqueado = situacao.BloqueadoAte is { } ate && ate > relogio.GetUtcNow() ? Comum.NaHora(ate) : null;

        return TypedResults.Ok(new CodigoMostrado(true, Comum.NaHora(situacao.DefinidoEm), bloqueado));
    }

    /// <summary>Define o código, ou troca o que havia: os erros seguidos zeram e o bloqueio acaba.</summary>
    private static async Task<IResult> Definir(PedidoDeCodigo pedido, ClaimsPrincipal usuario, BancoDoPonto banco, PimentaDoCodigo pimenta, TimeProvider relogio, CancellationToken cancelamento)
    {
        var cpf = usuario.Cpf();
        var codigo = CodigoPessoal.Novo(pedido.Codigo, cpf);
        await banco.Empresa(usuario).CodigosPessoais(pimenta).Definir(cpf, codigo, relogio.GetUtcNow(), cancelamento);

        return TypedResults.NoContent();
    }

    private static async Task<IResult> Apagar(string cpf, ClaimsPrincipal usuario, BancoDoPonto banco, PimentaDoCodigo pimenta, CancellationToken cancelamento)
    {
        var trabalhador = Cpf.De(cpf);

        return await banco.Empresa(usuario).CodigosPessoais(pimenta).Apagar(trabalhador, cancelamento)
            ? TypedResults.NoContent()
            : throw new NaoEncontrado($"O trabalhador {trabalhador} não tem código pessoal.");
    }
}

/// <param name="Codigo">Os seis dígitos que o trabalhador escolheu.</param>
internal sealed record PedidoDeCodigo(string Codigo);

/// <param name="Definido">Se o trabalhador já definiu o código. Sem ele, no quiosque, só o rosto o identifica.</param>
/// <param name="DefinidoEm">Quando o código foi definido.</param>
/// <param name="BloqueadoAte">Até quando o código está bloqueado pelos erros seguidos; nulo se não está.</param>
internal sealed record CodigoMostrado(bool Definido, string? DefinidoEm, string? BloqueadoAte);
