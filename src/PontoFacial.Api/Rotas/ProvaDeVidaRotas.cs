using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using PontoFacial.Api.Configuracao;
using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Comum;
using PontoFacial.Dominio.Documentos;
using PontoFacial.Dominio.Registro;
using PontoFacial.Persistencia;
using PontoFacial.Persistencia.Biometria;

namespace PontoFacial.Api.Rotas;

/// <summary>
/// A prova de vida diante da câmera, com o desafio sorteado e julgado no
/// servidor: o aparelho só mostra a instrução e manda os quadros, em tempo
/// real (ADR-0020). Aprovada, ela marca o ponto pelo rosto ou cadastra o
/// rosto.
/// </summary>
/// <remarks>
/// <para>
/// O trabalhador faz a prova no aparelho dele, autenticado; o quiosque, pelo
/// CPF que o trabalhador digitou. No quiosque, toda falha de identificação
/// tem a mesma mensagem — sem autorização, sem cadastro, rosto que não
/// confere —, para ninguém descobrir ali quem tem biometria.
/// </para>
/// <para>
/// A prova serve uma vez: terminou, aprovada ou não, ela sai da memória.
/// </para>
/// </remarks>
internal static class ProvaDeVidaRotas
{
    public const int QuadrosPorSegundo = 10;

    /// <summary>O maior lado do quadro, em pixels: o tamanho de uma webcam comum, de onde o rosto sai com folga.</summary>
    public const int LadoMaximo = 640;

    public const int QuadrosPorPedido = 10;

    public const int TamanhoMaximoDoQuadro = 300 * 1024;

    public const long TamanhoMaximoDoPedido = 4L * 1024 * 1024;

    /// <summary>A mensagem do quiosque para toda falha de identificação pelo rosto.</summary>
    public const string RostoNaoConfirmou = "O rosto não confirmou quem você é. Tente de novo ou marque pelo código pessoal.";

    public static void MapProvasDeVida(this IEndpointRouteBuilder app)
    {
        var provas = app.MapGroup("/api/provas-de-vida").WithTags("Prova de vida").RequireAuthorization(Autenticacao.TrabalhadorOuQuiosque);

        provas.MapPost(string.Empty, Abrir);
        provas.MapPost("/{id:guid}/quadros", Quadros).Accepts<QuadrosDaCamera>("multipart/form-data").Produces<ProvaMostrada>();
        provas.MapDelete("/{id:guid}", Cancelar);
    }

    private static async Task<IResult> Abrir(
        PedidoDeProva pedido,
        ClaimsPrincipal usuario,
        BancoDoPonto banco,
        IChaveMestra chaveMestra,
        ProvasEmAndamento provas,
        CancellationToken cancelamento)
    {
        if (!Enum.IsDefined(pedido.Finalidade) || (pedido.Coletor is { } coletorPedido && !Enum.IsDefined(coletorPedido)))
        {
            throw new ExcecaoDeDominio("A finalidade é Marcacao ou Cadastro, e o coletor é um dos do Arquivo Fonte de Dados.");
        }

        SessaoNaCamera sessao;

        if (usuario.IsInRole(Autenticacao.Quiosque))
        {
            if (pedido.Finalidade != Finalidade.Marcacao)
            {
                throw new ExcecaoDeDominio("No quiosque, a prova de vida é só para marcar o ponto: o rosto se cadastra no aplicativo de quem autorizou a biometria.");
            }

            if (pedido.Estabelecimento is not null || pedido.Coletor is not null)
            {
                throw new ExcecaoDeDominio("O quiosque marca no estabelecimento dele, como dispositivo eletrônico: o pedido não diz onde nem com quê.");
            }

            var cpf = Cpf.De(pedido.Cpf ?? throw new ExcecaoDeDominio("No quiosque, o trabalhador diz o CPF antes da prova de vida."));
            sessao = provas.Abrir(Dono(usuario), Finalidade.Marcacao, cpf, usuario.Estabelecimento(), Coletor.DispositivoEletronico);
        }
        else
        {
            sessao = await AbrirNoAparelho(pedido, usuario, banco, chaveMestra, provas, cancelamento);
        }

        return TypedResults.Created($"/api/provas-de-vida/{sessao.Id}", Mostrar(sessao, SituacaoDaProva.EmAndamento));
    }

    /// <summary>No aparelho do trabalhador, a prova só abre se puder dar em alguma coisa: os dados são dele, e ele sabe o que falta.</summary>
    private static async Task<SessaoNaCamera> AbrirNoAparelho(
        PedidoDeProva pedido,
        ClaimsPrincipal usuario,
        BancoDoPonto banco,
        IChaveMestra chaveMestra,
        ProvasEmAndamento provas,
        CancellationToken cancelamento)
    {
        if (pedido.Cpf is not null)
        {
            throw new ExcecaoDeDominio("A prova de vida é de quem está com o token: o pedido não leva CPF.");
        }

        var cpf = usuario.Cpf();
        var empresa = banco.Empresa(usuario);
        var biometria = empresa.Biometria(chaveMestra);

        if (await biometria.Autorizacoes.Vigente(cpf, cancelamento) is null)
        {
            throw new ExcecaoDeDominio("Você não tem autorização biométrica vigente: autorize no aplicativo, ou marque pelo código pessoal.");
        }

        if (pedido.Finalidade == Finalidade.Cadastro)
        {
            if (pedido.Estabelecimento is not null || pedido.Coletor is not null)
            {
                throw new ExcecaoDeDominio("O cadastro do rosto vale para a empresa inteira: o pedido não diz estabelecimento nem coletor.");
            }

            return provas.Abrir(Dono(usuario), Finalidade.Cadastro, cpf, null, null);
        }

        var estabelecimento = pedido.Estabelecimento ?? throw new ExcecaoDeDominio("Para marcar, o pedido diz em qual estabelecimento.");
        var coletor = pedido.Coletor ?? throw new ExcecaoDeDominio("Para marcar, o pedido diz o coletor: AplicativoMovel ou Navegador.");
        await empresa.Estabelecimentos.Obter(estabelecimento, cancelamento);

        if (await biometria.Cadastros.Obter(cpf, cancelamento) is null)
        {
            throw new ExcecaoDeDominio("Você ainda não cadastrou o rosto: cadastre no aplicativo, ou marque pelo código pessoal.");
        }

        return provas.Abrir(Dono(usuario), Finalidade.Marcacao, cpf, estabelecimento, coletor);
    }

    /// <summary>
    /// Os quadros da câmera, em ordem. Enquanto a prova anda, a resposta diz
    /// o que mostrar; aprovada, marca ou cadastra no mesmo pedido.
    /// </summary>
    private static async Task<IResult> Quadros(
        Guid id,
        HttpRequest requisicao,
        ClaimsPrincipal usuario,
        ProvasEmAndamento provas,
        BancoDoPonto banco,
        IChaveMestra chaveMestra,
        LimiarDeAceitacao limiar,
        TimeProvider relogio,
        ILogger<SessaoNaCamera> log,
        CancellationToken cancelamento)
    {
        var sessao = provas.Obter(id, Dono(usuario));
        var quadros = await LerQuadros(requisicao, cancelamento);

        await sessao.Vez.WaitAsync(cancelamento);

        try
        {
            sessao.Receber(quadros, relogio.GetUtcNow());

            if (sessao.Recusa is null && !sessao.Pronta)
            {
                return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.EmAndamento));
            }

            provas.Encerrar(id);

            if (sessao.Recusa is { } recusa)
            {
                return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.Recusada, recusa));
            }

            var empresa = banco.Empresa(sessao.Dono.Empresa);

            return sessao.Finalidade == Finalidade.Marcacao
                ? await Marcar(sessao, empresa, empresa.Biometria(chaveMestra), limiar, relogio, log, cancelamento)
                : await Cadastrar(sessao, empresa.Biometria(chaveMestra), limiar, relogio, cancelamento);
        }
        finally
        {
            sessao.Vez.Release();
        }
    }

    private static async Task<IResult> Cancelar(Guid id, ClaimsPrincipal usuario, ProvasEmAndamento provas)
    {
        var sessao = provas.Obter(id, Dono(usuario));
        provas.Encerrar(sessao.Id);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// A prova aprovada identifica pelo rosto, conferido com o cadastro, e a
    /// marcação entra na fila com a hora do servidor (ADR-0019).
    /// </summary>
    private static async Task<IResult> Marcar(
        SessaoNaCamera sessao,
        EmpresaNoBanco empresa,
        BiometriaDaEmpresa biometria,
        LimiarDeAceitacao limiar,
        TimeProvider relogio,
        ILogger log,
        CancellationToken cancelamento)
    {
        var noQuiosque = sessao.Dono.Papel == Autenticacao.Quiosque;
        var cpf = DoTrabalhador(sessao);
        var autorizacao = await biometria.Autorizacoes.Vigente(cpf, cancelamento);
        var cadastro = autorizacao is null ? null : await biometria.Cadastros.Obter(cpf, cancelamento);
        var conferencia = cadastro?.Conferir(sessao.Aprovadas[0], limiar);

        if (autorizacao is null || conferencia is not { Conferiu: true })
        {
            var motivo = autorizacao is null ? "sem autorização vigente" : cadastro is null ? "sem rosto cadastrado" : "o rosto não conferiu com o cadastro";
            log.RostoNaoIdentificou(sessao.Dono.Empresa, sessao.Estabelecimento, motivo);
            sessao.Recusar(noQuiosque || (autorizacao is not null && cadastro is not null)
                ? RostoNaoConfirmou
                : "Você não tem o rosto cadastrado com autorização vigente: marque pelo código pessoal.");

            return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.Recusada, sessao.Recusa));
        }

        try
        {
            var trabalhador = await empresa.Trabalhadores.Obter(cpf, cancelamento);
            var marcacao = await empresa.Registros.Gravar(
                sessao.Estabelecimento!.Value,
                registro => registro.MarcarOnLine(IdentificacaoDoTrabalhador.PorRosto(autorizacao, conferencia, relogio.GetUtcNow()), sessao.Coletor!.Value),
                cancelamento);

            return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.Concluida, marcacao: MarcacaoRotas.Confirmada(sessao.Estabelecimento.Value, trabalhador.Nome, marcacao)));
        }
        catch (ExcecaoDeDominio erro)
        {
            sessao.Recusar(erro.Message);

            return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.Recusada, erro.Message));
        }
    }

    /// <summary>As duas provas aprovadas viram o cadastro do rosto, no lugar do anterior, se havia.</summary>
    private static async Task<IResult> Cadastrar(
        SessaoNaCamera sessao,
        BiometriaDaEmpresa biometria,
        LimiarDeAceitacao limiar,
        TimeProvider relogio,
        CancellationToken cancelamento)
    {
        try
        {
            var autorizacao = await biometria.Autorizacoes.Vigente(DoTrabalhador(sessao), cancelamento)
                ?? throw new ExcecaoDeDominio("Sem autorização biométrica vigente, o rosto não é cadastrado.");
            var cadastro = CadastroFacial.Cadastrar(autorizacao, sessao.Aprovadas, limiar, relogio.GetUtcNow());
            await biometria.Cadastros.Gravar(cadastro, cancelamento);

            return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.Concluida, cadastro: new CadastroFeito(Comum.NaHora(cadastro.CadastradoEm))));
        }
        catch (ExcecaoDeDominio erro)
        {
            sessao.Recusar(erro.Message);

            return TypedResults.Ok(Mostrar(sessao, SituacaoDaProva.Recusada, erro.Message));
        }
    }

    /// <summary>A marcação e o cadastro são sempre de um trabalhador; só a gravação do ensaio não tem.</summary>
    private static Cpf DoTrabalhador(SessaoNaCamera sessao) =>
        sessao.Trabalhador ?? throw new InvalidOperationException("A prova de marcação e a de cadastro são de um trabalhador.");

    /// <summary>
    /// Os quadros do formulário: um campo <c>quadro</c> com a imagem e um
    /// <c>em</c> com o tempo dela, para cada quadro, na ordem. Nada mais.
    /// </summary>
    internal static async Task<IReadOnlyList<QuadroRecebido>> LerQuadros(HttpRequest requisicao, CancellationToken cancelamento)
    {
        if (!requisicao.HasFormContentType)
        {
            throw new BadHttpRequestException("Os quadros vão em multipart/form-data: um campo \"quadro\" com a imagem e um \"em\" com o tempo, para cada quadro.");
        }

        if (requisicao.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } tamanho)
        {
            tamanho.MaxRequestBodySize = TamanhoMaximoDoPedido;
        }

        IFormCollection formulario;

        try
        {
            formulario = await requisicao.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = TamanhoMaximoDoPedido, ValueCountLimit = (2 * QuadrosPorPedido) + 2 }, cancelamento);
        }
        catch (InvalidDataException erro)
        {
            throw new BadHttpRequestException("O formulário dos quadros passa do tamanho que a API aceita.", erro);
        }

        var imagens = formulario.Files;
        var tempos = formulario["em"];

        if (formulario.Keys.Any(campo => campo != "em") || imagens.Any(imagem => imagem.Name != "quadro"))
        {
            throw new BadHttpRequestException("O formulário dos quadros só tem os campos \"quadro\" e \"em\".");
        }

        if (imagens.Count is 0 or > QuadrosPorPedido)
        {
            throw new BadHttpRequestException(string.Create(CultureInfo.InvariantCulture, $"Cada pedido leva de 1 a {QuadrosPorPedido} quadros; vieram {imagens.Count}."));
        }

        if (tempos.Count != imagens.Count)
        {
            throw new BadHttpRequestException("Cada quadro leva o seu tempo: um campo \"em\" para cada \"quadro\", na mesma ordem.");
        }

        var quadros = new List<QuadroRecebido>(imagens.Count);

        for (var i = 0; i < imagens.Count; i++)
        {
            if (imagens[i].Length is 0 or > TamanhoMaximoDoQuadro)
            {
                throw new BadHttpRequestException(string.Create(CultureInfo.InvariantCulture, $"Cada quadro tem até {TamanhoMaximoDoQuadro / 1024} KB."));
            }

            if (!long.TryParse(tempos[i], NumberStyles.None, CultureInfo.InvariantCulture, out var em))
            {
                throw new BadHttpRequestException("O tempo de cada quadro é um número inteiro de milissegundos desde o começo da prova.");
            }

            using var memoria = new MemoryStream((int)imagens[i].Length);
            await imagens[i].CopyToAsync(memoria, cancelamento);
            quadros.Add(new QuadroRecebido(memoria.ToArray(), em));
        }

        return quadros;
    }

    private static DonoDaProva Dono(ClaimsPrincipal usuario) =>
        usuario.IsInRole(Autenticacao.Quiosque)
            ? new DonoDaProva(usuario.Empresa(), Autenticacao.Quiosque, $"{usuario.Estabelecimento()}|{usuario.FindFirstValue(Autenticacao.ClaimDoAparelho)}")
            : new DonoDaProva(usuario.Empresa(), Autenticacao.Trabalhador, usuario.Cpf().Numero);

    private static ProvaMostrada Mostrar(SessaoNaCamera sessao, SituacaoDaProva situacao, string? mensagem = null, MarcacaoConfirmada? marcacao = null, CadastroFeito? cadastro = null)
    {
        var andando = situacao == SituacaoDaProva.EmAndamento;

        return new ProvaMostrada(
            sessao.Id,
            sessao.Finalidade,
            situacao,
            sessao.NumeroDaProva,
            sessao.ProvasPedidas,
            andando ? sessao.Atual.Instrucao : null,
            andando ? sessao.Atual.Aviso : null,
            andando ? sessao.Atual.MovimentoPedido : null,
            mensagem,
            marcacao,
            cadastro,
            $"/api/provas-de-vida/{sessao.Id}/quadros",
            QuadrosPorSegundo,
            LadoMaximo);
    }
}

/// <summary>O pedido de uma prova de vida.</summary>
/// <param name="Finalidade">Marcar o ponto pelo rosto, ou cadastrar o rosto.</param>
/// <param name="Estabelecimento">Onde marcar, no aparelho do trabalhador. O quiosque marca no dele.</param>
/// <param name="Coletor">De onde a marcação vem, no aparelho do trabalhador: AplicativoMovel ou Navegador.</param>
/// <param name="Cpf">Quem vai marcar, no quiosque. No aparelho, é o dono do token.</param>
internal sealed record PedidoDeProva(Finalidade Finalidade, Guid? Estabelecimento = null, Coletor? Coletor = null, string? Cpf = null);

/// <summary>Os campos do formulário dos quadros, para o contrato: um <c>quadro</c> e um <c>em</c> para cada quadro.</summary>
/// <param name="Quadro">A imagem do quadro, em JPEG, PNG ou WebP, de até 300 KB.</param>
/// <param name="Em">Quando a câmera tirou o quadro, em milissegundos desde a abertura da prova.</param>
internal sealed record QuadrosDaCamera(IFormFile Quadro, long Em);

/// <summary>Em que pé está a prova.</summary>
internal enum SituacaoDaProva
{
    EmAndamento = 1,

    /// <summary>A prova não passou, ou o rosto não identificou: a mensagem diz o que fazer.</summary>
    Recusada = 2,

    /// <summary>A marcação foi feita, ou o rosto foi cadastrado.</summary>
    Concluida = 3,
}

/// <summary>A prova de vida, como a tela a mostra.</summary>
/// <param name="Prova">Qual prova está sendo feita: no cadastro, a 1 e a 2.</param>
/// <param name="Provas">Quantas provas a finalidade pede.</param>
/// <param name="Instrucao">O que dizer a quem está diante da câmera, enquanto a prova anda.</param>
/// <param name="Aviso">Antes de a prova começar, por que o quadro não serviu.</param>
/// <param name="Movimento">O movimento pedido agora, para a seta: Esquerda e Direita são as da pessoa.</param>
/// <param name="Mensagem">Na recusa, o que aconteceu e o que fazer.</param>
/// <param name="Quadros">Para onde mandar os quadros.</param>
/// <param name="QuadrosPorSegundo">Quantos quadros por segundo mandar.</param>
/// <param name="LadoMaximo">O maior lado do quadro, em pixels.</param>
internal sealed record ProvaMostrada(
    Guid Id,
    Finalidade Finalidade,
    SituacaoDaProva Situacao,
    int Prova,
    int Provas,
    string? Instrucao,
    string? Aviso,
    Movimento? Movimento,
    string? Mensagem,
    MarcacaoConfirmada? Marcacao,
    CadastroFeito? Cadastro,
    string Quadros,
    int QuadrosPorSegundo,
    int LadoMaximo);

/// <summary>O rosto cadastrado.</summary>
internal sealed record CadastroFeito(string CadastradoEm);
