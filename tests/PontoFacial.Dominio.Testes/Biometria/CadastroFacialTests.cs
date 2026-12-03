using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Comum;
using PontoFacial.Dominio.Testes.Biometria.Vivacidade;

namespace PontoFacial.Dominio.Testes.Biometria;

/*
 * Vetores de quatro dimensões fazem o papel do rosto: as três capturas do
 * João apontam quase para o mesmo lado; a da Maria, para outro.
 */
public sealed class CadastroFacialTests
{
    private static readonly LimiarDeAceitacao Limiar = LimiarDeAceitacao.De("teste-4d", 0.5, "valor de teste");

    private static readonly ModeloFacial[] CapturasDoJoao =
    [
        ModeloFacial.De("teste-4d", [1f, 0.2f, 0f, 0f]),
        ModeloFacial.De("teste-4d", [1f, 0f, 0.2f, 0f]),
        ModeloFacial.De("teste-4d", [1f, 0f, 0f, 0.2f]),
    ];

    private static readonly ModeloFacial RostoDaMaria = ModeloFacial.De("teste-4d", [0f, 1f, 0f, 0f]);

    [Fact]
    public void O_modelo_e_a_media_das_capturas_com_norma_1()
    {
        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0));

        var esperado = ModeloFacial.De("teste-4d", [3f, 0.2f, 0.2f, 0.2f]);
        Assert.Equal(1.0, cadastro.Modelo.Similaridade(esperado), 6);
        Assert.Equal(Exemplos.Construtora.Documento, cadastro.Empregador);
        Assert.Equal(Exemplos.Joao.Cpf, cadastro.Trabalhador);
        Assert.Equal(Exemplos.Em(23, 8, 0), cadastro.CadastradoEm);
    }

    [Fact]
    public void Sem_autorizacao_vigente_o_rosto_nao_e_cadastrado()
    {
        var autorizacao = Autorizacao();
        autorizacao.Revogar(Exemplos.Em(23, 7, 30));

        var erro = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(autorizacao, CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0)));

        Assert.Equal("Sem autorização biométrica vigente, o rosto não é cadastrado.", erro.Message);
    }

    [Fact]
    public void O_cadastro_pede_pelo_menos_tres_capturas()
    {
        var erro = Assert.Throws<ExcecaoDeDominio>(() =>
            CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao[..2], Limiar, Exemplos.Em(23, 8, 0)));

        Assert.Equal("O cadastro do rosto pede pelo menos 3 capturas; vieram 2.", erro.Message);
    }

    [Fact]
    public void Uma_captura_de_outro_rosto_recusa_o_cadastro_inteiro()
    {
        ModeloFacial[] capturas = [CapturasDoJoao[0], CapturasDoJoao[1], RostoDaMaria];

        var erro = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(Autorizacao(), capturas, Limiar, Exemplos.Em(23, 8, 0)));

        Assert.Equal(
            "As capturas 1 e 3 não conferem entre si: similaridade 0,196, abaixo do limiar 0,500. "
            + "Refaça o cadastro só com o trabalhador diante da câmera.",
            erro.Message);
    }

    [Fact]
    public void Captura_de_outro_reconhecedor_e_recusada()
    {
        ModeloFacial[] capturas = [CapturasDoJoao[0], CapturasDoJoao[1], ModeloFacial.De("outro", [1f, 0f, 0f, 0f])];

        var erro = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(Autorizacao(), capturas, Limiar, Exemplos.Em(23, 8, 0)));

        Assert.Equal("A captura 3 é do reconhecedor outro, e o limiar, do teste-4d.", erro.Message);
    }

    [Fact]
    public void A_conferencia_aceita_o_mesmo_rosto_e_recusa_outro()
    {
        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0));

        var doJoao = cadastro.Conferir(ModeloFacial.De("teste-4d", [1f, 0.1f, 0.1f, 0f]), Limiar, Exemplos.Em(24, 7, 58));
        var daMaria = cadastro.Conferir(RostoDaMaria, Limiar, Exemplos.Em(24, 7, 59));

        Assert.True(doJoao.Conferiu);
        Assert.False(daMaria.Conferiu);
        Assert.Equal(Exemplos.Joao.Cpf, daMaria.Trabalhador);
        Assert.Equal(Exemplos.Em(24, 7, 59), daMaria.Em);
        Assert.Same(Limiar, daMaria.Limiar);
    }

    [Fact]
    public void A_conferencia_usa_um_limiar_do_mesmo_reconhecedor()
    {
        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0));
        var deOutro = LimiarDeAceitacao.De("sface-2021dec", 0.4, "valor de teste");

        var erro = Assert.Throws<ExcecaoDeDominio>(() => cadastro.Conferir(CapturasDoJoao[0], deOutro, Exemplos.Em(24, 7, 58)));

        Assert.Equal("O limiar é do reconhecedor sface-2021dec, e o cadastro, do teste-4d.", erro.Message);
    }

    [Fact]
    public void A_conferencia_pela_prova_de_vida_tem_o_instante_e_a_prova()
    {
        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0));
        var prova = RostosDeTeste.Prova(RostosDeTeste.JoaoNaPortaria, Exemplos.Em(24, 7, 58));

        var conferencia = cadastro.Conferir(prova, Limiar);

        Assert.True(conferencia.Conferiu);
        Assert.Same(prova, conferencia.Prova);
        Assert.Equal(Exemplos.Em(24, 7, 58), conferencia.Em);
        Assert.Equal(cadastro.Modelo.Similaridade(RostosDeTeste.JoaoNaPortaria), conferencia.Similaridade, 9);
    }

    [Fact]
    public void Os_rostos_do_comeco_e_do_fim_da_prova_tem_de_conferir_os_dois()
    {
        /*
         * O João começa a prova e a Maria termina: o acompanhamento não
         * deixaria, mas, se deixasse, a conferência ficaria com o pior dos
         * dois rostos e recusaria.
         */
        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0));
        var trocada = RostosDeTeste.Prova(RostosDeTeste.JoaoNaPortaria, RostoDaMaria, Exemplos.Em(24, 7, 58));

        var conferencia = cadastro.Conferir(trocada, Limiar);

        Assert.False(conferencia.Conferiu);
        Assert.Equal(cadastro.Modelo.Similaridade(RostoDaMaria), conferencia.Similaridade, 9);
    }

    [Fact]
    public void A_prova_de_vida_recusada_nao_se_confere()
    {
        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), CapturasDoJoao, Limiar, Exemplos.Em(23, 8, 0));
        var desafio = Desafio.De([Movimento.Esquerda, Movimento.Cima, Movimento.Direita]);
        var sessao = Cenas.Iniciar(Cenas.Cabeca, desafio);
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1), Cenas.Ver(Cenas.Cabeca, -30)));

        var erro = Assert.Throws<ExcecaoDeDominio>(() => cadastro.Conferir(sessao.Resultado!, Limiar));

        Assert.Equal("A prova de vida não passou: não há rosto para conferir com o cadastro.", erro.Message);
    }

    [Fact]
    public void Pelo_coletor_o_cadastro_sai_de_duas_provas_de_vida_com_o_rosto_do_comeco_e_o_do_fim_de_cada_uma()
    {
        ProvaDeVida[] provas =
        [
            RostosDeTeste.Prova(CapturasDoJoao[0], CapturasDoJoao[1], Exemplos.Em(23, 8, 0)),
            RostosDeTeste.Prova(CapturasDoJoao[2], CapturasDoJoao[0], Exemplos.Em(23, 8, 1)),
        ];

        var cadastro = CadastroFacial.Cadastrar(Autorizacao(), provas, Limiar, Exemplos.Em(23, 8, 1));

        // A média das quatro capturas: a primeira entra duas vezes.
        var esperado = ModeloFacial.Media([CapturasDoJoao[0], CapturasDoJoao[1], CapturasDoJoao[2], CapturasDoJoao[0]]);
        Assert.Equal(1.0, cadastro.Modelo.Similaridade(esperado), 6);
        Assert.Equal(2, CadastroFacial.ProvasDoCadastro);
        Assert.Equal(Exemplos.Joao.Cpf, cadastro.Trabalhador);
        Assert.Equal(Exemplos.Em(23, 8, 1), cadastro.CadastradoEm);
    }

    [Fact]
    public void O_cadastro_pelo_coletor_pede_duas_provas_aprovadas_e_ja_feitas()
    {
        var aprovada = RostosDeTeste.Prova(CapturasDoJoao[0], Exemplos.Em(23, 8, 0));
        var sessao = Cenas.Iniciar(Cenas.Cabeca, Desafio.De([Movimento.Esquerda, Movimento.Cima, Movimento.Direita]));
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1), null));

        var uma = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(Autorizacao(), [aprovada], Limiar, Exemplos.Em(23, 8, 1)));
        var recusada = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(Autorizacao(), [aprovada, sessao.Resultado!], Limiar, Exemplos.Em(23, 8, 1)));
        var depois = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(Autorizacao(), [aprovada, aprovada], Limiar, Exemplos.Em(23, 7, 59)));

        Assert.Equal("O cadastro do rosto pede 2 provas de vida aprovadas; vieram 1.", uma.Message);
        Assert.Equal("A prova de vida 2 não passou: o rosto só é cadastrado com as provas aprovadas.", recusada.Message);
        Assert.Equal("A prova de vida 1 terminou depois do cadastro: o cadastro vem das provas já feitas.", depois.Message);
    }

    [Fact]
    public void Outro_rosto_numa_das_provas_recusa_o_cadastro_inteiro()
    {
        ProvaDeVida[] provas =
        [
            RostosDeTeste.Prova(CapturasDoJoao[0], Exemplos.Em(23, 8, 0)),
            RostosDeTeste.Prova(RostoDaMaria, Exemplos.Em(23, 8, 1)),
        ];

        var erro = Assert.Throws<ExcecaoDeDominio>(() => CadastroFacial.Cadastrar(Autorizacao(), provas, Limiar, Exemplos.Em(23, 8, 1)));

        Assert.StartsWith("As capturas 1 e 3 não conferem entre si", erro.Message, StringComparison.Ordinal);
    }

    private static AutorizacaoBiometrica Autorizacao() =>
        AutorizacaoBiometrica.Conceder(Exemplos.Construtora, Exemplos.Joao, Exemplos.Termo, Exemplos.Em(23, 7, 0));
}
