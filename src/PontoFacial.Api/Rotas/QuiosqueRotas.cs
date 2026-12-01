using System.Globalization;
using System.Security.Claims;
using PontoFacial.Api.Configuracao;
using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Cadastro;
using PontoFacial.Dominio.Documentos;
using PontoFacial.Dominio.Registro;
using PontoFacial.Persistencia;
using PontoFacial.Persistencia.Cadastro;

namespace PontoFacial.Api.Rotas;

/// <summary>
/// O tablet da portaria, em modo quiosque: o trabalhador diz o CPF e se
/// identifica pelo rosto, na prova de vida, ou pelo código pessoal, aqui
/// (ADR-0018 e ADR-0020).
/// </summary>
/// <remarks>
/// O quiosque não é ninguém: o token dele tem a empresa, o estabelecimento e o
/// aparelho, e nenhum CPF. Ele marca no estabelecimento dele, como
/// dispositivo eletrônico, e não lê nada do ponto de ninguém.
/// </remarks>
internal static class QuiosqueRotas
{
    public const string NaoConfere = "O CPF ou o código pessoal não confere. Confira e tente de novo.";

    public static void MapQuiosque(this IEndpointRouteBuilder app)
    {
        var quiosque = app.MapGroup("/api/quiosque").WithTags("Quiosque").RequireAuthorization(Autenticacao.SoQuiosque);

        quiosque.MapGet(string.Empty, Mostrar);
        quiosque.MapPost("/marcacoes", MarcarPeloCodigo);
    }

    /// <summary>Onde o quiosque está, para a tela mostrar o endereço e a hora local.</summary>
    private static async Task<IResult> Mostrar(ClaimsPrincipal usuario, BancoDoPonto banco, CancellationToken cancelamento)
    {
        var estabelecimento = usuario.Estabelecimento();
        var lido = await banco.Empresa(usuario).Estabelecimentos.Obter(estabelecimento, cancelamento);

        return TypedResults.Ok(new QuiosqueMostrado(estabelecimento, lido.Local, lido.Fuso.Id));
    }

    /// <summary>
    /// A marcação pelo código pessoal: o código confere, e a marcação entra na
    /// fila com a hora do servidor, como qualquer outra (ADR-0017).
    /// </summary>
    private static async Task<IResult> MarcarPeloCodigo(
        PedidoDoQuiosque pedido,
        ClaimsPrincipal usuario,
        BancoDoPonto banco,
        PimentaDoCodigo pimenta,
        TimeProvider relogio,
        CancellationToken cancelamento)
    {
        var cpf = Cpf.De(pedido.Cpf);
        var digitado = CodigoPessoal.Digitado(pedido.Codigo);
        var empresa = banco.Empresa(usuario);
        var estabelecimento = usuario.Estabelecimento();
        var agora = relogio.GetUtcNow();
        var conferencia = await empresa.CodigosPessoais(pimenta).Conferir(cpf, digitado, agora, cancelamento);

        if (conferencia.Resultado == ResultadoDoCodigo.Bloqueado)
        {
            var local = await empresa.Estabelecimentos.Obter(estabelecimento, cancelamento);
            var ate = local.NaHoraLocal(conferencia.BloqueadoAte!.Value);

            throw new CodigoBloqueado(string.Create(
                CultureInfo.InvariantCulture,
                $"Erros demais em seguida: o código pessoal deste CPF volta a valer às {ate:HH:mm}. Até lá, marque pelo rosto, ou procure o RH."))
            {
                Falta = conferencia.BloqueadoAte.Value - agora,
            };
        }

        if (conferencia.Resultado != ResultadoDoCodigo.Conferiu)
        {
            throw new NaoIdentificado(NaoConfere);
        }

        var empregador = await empresa.Empregador(cancelamento);
        var trabalhador = await empresa.Trabalhadores.Obter(cpf, cancelamento);
        var marcacao = await empresa.Registros.Gravar(
            estabelecimento,
            registro => registro.MarcarOnLine(IdentificacaoDoTrabalhador.PorCodigoPessoal(empregador, trabalhador, relogio.GetUtcNow()), Coletor.DispositivoEletronico),
            cancelamento);
        var confirmada = MarcacaoRotas.Confirmada(estabelecimento, trabalhador.Nome, marcacao);

        return TypedResults.Created(confirmada.Comprovante, confirmada);
    }
}

/// <summary>Onde o quiosque está.</summary>
internal sealed record QuiosqueMostrado(Guid Estabelecimento, string Local, string Fuso);

/// <param name="Cpf">O CPF que o trabalhador digitou, com ou sem pontos.</param>
/// <param name="Codigo">Os seis dígitos do código pessoal dele.</param>
internal sealed record PedidoDoQuiosque(string Cpf, string Codigo);
