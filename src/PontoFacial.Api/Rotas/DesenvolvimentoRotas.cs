using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PontoFacial.Api.Configuracao;
using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Cadastro;
using PontoFacial.Dominio.Documentos;
using PontoFacial.Persistencia;
using PontoFacial.Persistencia.Cadastro;

namespace PontoFacial.Api.Rotas;

/// <summary>
/// Só no ambiente Development: a obra de exemplo montada de uma vez, com os
/// tokens que um provedor de identidade emitiria, para abrir o aplicativo
/// sem ter um. Fora de Development, estas rotas não existem.
/// </summary>
/// <remarks>
/// Os tokens são assinados com a chave da configuração ou, sem ela, com a de
/// desenvolvimento, derivada da semente pública (ADR-0017). O código pessoal
/// do João é o do exemplo do README, e só vale nesta obra.
/// </remarks>
internal static class DesenvolvimentoRotas
{
    public const string CodigoDoJoao = "402719";

    public static readonly TimeSpan ValidadeDosTokens = TimeSpan.FromHours(12);

    public static void MapDesenvolvimento(this IEndpointRouteBuilder app)
    {
        var desenvolvimento = app.MapGroup("/desenvolvimento").ExcludeFromDescription();

        desenvolvimento.MapGet(string.Empty, () => TypedResults.Ok(new AmbienteDeDesenvolvimento("Development")));
        desenvolvimento.MapPost("/obra-de-exemplo", MontarObra);

        // A gravação das provas de vida para medir a falsa rejeição (ADR-0022).
        var gravacoes = desenvolvimento.MapGroup("/gravacoes");
        gravacoes.MapGet(string.Empty, SituacaoDasGravacoes);
        gravacoes.MapPost(string.Empty, AbrirGravacao);
        gravacoes.MapPost("/{id:guid}/quadros", QuadrosDaGravacao);
        gravacoes.MapDelete("/{id:guid}", (Guid id, GravacoesDeProvas provas) => provas.Cancelar(id) ? TypedResults.NoContent() : throw new NaoEncontrado("Esta gravação não existe mais."));
    }

    private static Ok<SituacaoDasGravacoes> SituacaoDasGravacoes(GravacoesDeProvas provas)
    {
        var pasta = provas.Pasta();
        var (gravadas, aprovadas) = provas.Contar();

        return TypedResults.Ok(new SituacaoDasGravacoes(pasta, gravadas, aprovadas));
    }

    private static Created<GravacaoMostrada> AbrirGravacao(PedidoDeGravacao pedido, GravacoesDeProvas provas)
    {
        var sessao = provas.Abrir(pedido.Condicao);

        return TypedResults.Created($"/desenvolvimento/gravacoes/{sessao.Id}", Mostrar(sessao, SituacaoDaProva.EmAndamento));
    }

    /// <summary>Os quadros vão para a prova de verdade e para a pasta; no fim, o resultado com o relevo de cada movimento.</summary>
    private static async Task<IResult> QuadrosDaGravacao(Guid id, HttpRequest requisicao, GravacoesDeProvas provas, TimeProvider relogio, CancellationToken cancelamento)
    {
        var sessao = provas.Obter(id);
        var quadros = await ProvaDeVidaRotas.LerQuadros(requisicao, cancelamento);

        await sessao.Vez.WaitAsync(cancelamento);

        try
        {
            sessao.Receber(quadros, relogio.GetUtcNow());

            if (sessao.Recusa is null && !sessao.Pronta)
            {
                return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.EmAndamento));
            }

            var (prova, pasta) = provas.Encerrar(id, sessao.Recusa);
            var resultado = new ResultadoDaGravacao(
                pasta,
                prova is { Aprovada: true },
                prova?.Motivo?.ToString() ?? (prova is null ? "RecusadaPeloServidor" : null),
                prova?.MenorRelevo,
                [.. (prova?.Movimentos ?? []).Select(feito => new MovimentoGravado(feito.Movimento, feito.Relevo, feito.QuadrosMedidos, feito.Duracao.TotalSeconds))]);

            return TypedResults.Ok(Mostrar(sessao, sessao.Pronta ? SituacaoDaProva.Concluida : SituacaoDaProva.Recusada, sessao.Recusa, resultado));
        }
        finally
        {
            sessao.Vez.Release();
        }
    }

    private static GravacaoMostrada Mostrar(SessaoNaCamera sessao, SituacaoDaProva situacao, string? mensagem = null, ResultadoDaGravacao? resultado = null)
    {
        var andando = situacao == SituacaoDaProva.EmAndamento;

        return new GravacaoMostrada(
            sessao.Id,
            situacao,
            andando ? sessao.Atual.Instrucao : null,
            andando ? sessao.Atual.Aviso : null,
            andando ? sessao.Atual.MovimentoPedido : null,
            mensagem,
            $"/desenvolvimento/gravacoes/{sessao.Id}/quadros",
            ProvaDeVidaRotas.QuadrosPorSegundo,
            ProvaDeVidaRotas.LadoMaximo,
            resultado);
    }

    /// <summary>
    /// Uma construtora nova, com a obra de Santos, o João e a Maria incluídos
    /// no registro aberto agora, e o código pessoal do João definido.
    /// </summary>
    private static async Task<IResult> MontarObra(
        BancoDoPonto banco,
        PimentaDoCodigo pimenta,
        TimeProvider relogio,
        IConfiguration configuracao,
        IHostEnvironment ambiente,
        CancellationToken cancelamento)
    {
        var empregador = Empregador.Novo(CnpjSorteado(), "Construtora Horizonte Ltda.");
        var empresa = await banco.Cadastrar(empregador, cancelamento);
        var obra = await empresa.Estabelecimentos.Cadastrar(Estabelecimento.Novo(empregador, "Rua das Palmeiras, 100 - Santos/SP", "America/Sao_Paulo"), cancelamento);
        var joao = Trabalhador.Novo("João da Silva", Cpf.De("529.982.247-25"), new DateOnly(2026, 3, 2), "Pedreiro");
        var maria = Trabalhador.Novo("Maria Souza", Cpf.De("111.444.777-35"), new DateOnly(2026, 5, 4), "Mestre de obras");
        var rh = Cpf.De("123.456.789-09");
        var agora = relogio.GetUtcNow();

        await empresa.Trabalhadores.Gravar(joao, cancelamento);
        await empresa.Trabalhadores.Gravar(maria, cancelamento);
        await empresa.Registros.Abrir(obra, rh, agora, cancelamento);
        await empresa.Registros.Gravar(obra, registro => registro.IncluirTrabalhador(joao, rh, agora), cancelamento);
        await empresa.Registros.Gravar(obra, registro => registro.IncluirTrabalhador(maria, rh, agora), cancelamento);
        await empresa.CodigosPessoais(pimenta).Definir(joao.Cpf, CodigoPessoal.Novo(CodigoDoJoao, joao.Cpf), agora, cancelamento);

        // A validade do token é conferida pelo relógio do sistema, como faria com o de um provedor de identidade.
        var chave = Autenticacao.ChaveDosTokens(configuracao, ambiente);
        var emitidoEm = DateTime.UtcNow;
        string Token(params Claim[] claims) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Servicos.Obrigatorio(configuracao, "Autenticacao:Emissor"),
            Audience = Servicos.Obrigatorio(configuracao, "Autenticacao:Publico"),
            Subject = new ClaimsIdentity([new Claim(Autenticacao.ClaimDaEmpresa, empresa.Id.ToString()), .. claims]),
            Expires = emitidoEm + ValidadeDosTokens,
            IssuedAt = emitidoEm,
            NotBefore = emitidoEm,
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(chave), SecurityAlgorithms.HmacSha256),
        });
        string DaPessoa(string papel, Cpf cpf) => Token(new Claim(Autenticacao.ClaimDoPapel, papel), new Claim(Autenticacao.ClaimDoCpf, cpf.Numero));

        return TypedResults.Ok(new ObraDeExemplo(
            empresa.Id,
            obra,
            CodigoDoJoao,
            new TokensDeExemplo(
                DaPessoa(Autenticacao.Rh, rh),
                DaPessoa(Autenticacao.Gestor, Cpf.De("390.533.447-05")),
                DaPessoa(Autenticacao.Trabalhador, joao.Cpf),
                DaPessoa(Autenticacao.Trabalhador, maria.Cpf),
                Token(
                    new Claim(Autenticacao.ClaimDoPapel, Autenticacao.Quiosque),
                    new Claim(Autenticacao.ClaimDoEstabelecimento, obra.ToString()),
                    new Claim(Autenticacao.ClaimDoAparelho, "tablet-da-portaria")))));
    }

    /// <summary>Um CNPJ válido com a raiz sorteada: cada obra de exemplo é uma construtora nova.</summary>
    private static Cnpj CnpjSorteado()
    {
        var raiz = string.Concat(RandomNumberGenerator.GetInt32(10_000_000, 100_000_000).ToString(CultureInfo.InvariantCulture), "0001");
        var primeiro = Verificador(raiz);

        return Cnpj.De(string.Concat(raiz, primeiro, Verificador(raiz + primeiro)));
    }

    private static char Verificador(string digitos)
    {
        var soma = 0;
        var peso = 2;

        for (var posicao = digitos.Length - 1; posicao >= 0; posicao--)
        {
            soma += (digitos[posicao] - '0') * peso;
            peso = peso == 9 ? 2 : peso + 1;
        }

        var resto = soma % 11;

        return resto < 2 ? '0' : (char)('0' + (11 - resto));
    }
}

internal sealed record AmbienteDeDesenvolvimento(string Ambiente);

/// <summary>A obra de exemplo: os ids, o código do João e um token para cada papel.</summary>
internal sealed record ObraDeExemplo(Guid Empresa, Guid Obra, string CodigoDoJoao, TokensDeExemplo Tokens);

internal sealed record TokensDeExemplo(string Rh, string Gestor, string Joao, string Maria, string Quiosque);

/// <summary>Onde as provas são gravadas, quantas já foram e quantas a prova de vida aprovou.</summary>
internal sealed record SituacaoDasGravacoes(string Pasta, int Gravadas, int Aprovadas);

/// <param name="Condicao">Como a prova foi feita, para o relatório: "contraluz, com óculos", "celular, luz de frente".</param>
internal sealed record PedidoDeGravacao(string Condicao);

/// <summary>A gravação, com os mesmos campos da prova de vida que o aplicativo já lê, e o resultado no fim.</summary>
internal sealed record GravacaoMostrada(
    Guid Id,
    SituacaoDaProva Situacao,
    string? Instrucao,
    string? Aviso,
    Movimento? Movimento,
    string? Mensagem,
    string Quadros,
    int QuadrosPorSegundo,
    int LadoMaximo,
    ResultadoDaGravacao? Resultado);

/// <param name="Sessao">A pasta da sessão, dentro da pasta das gravações.</param>
/// <param name="Motivo">Por que a prova recusou; "RecusadaPeloServidor" quando foram os quadros atrasados ou adiantados.</param>
internal sealed record ResultadoDaGravacao(string Sessao, bool Aprovada, string? Motivo, double? MenorRelevo, IReadOnlyList<MovimentoGravado> Movimentos);

internal sealed record MovimentoGravado(Movimento Movimento, double Relevo, int QuadrosMedidos, double Segundos);
