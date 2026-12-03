using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PontoFacial.Api.Rotas;
using PontoFacial.Api.Vivacidade;
using PontoFacial.Dominio.Biometria;
using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Registro;
using PontoFacial.Dominio.Testes;

namespace PontoFacial.Api.Testes;

/*
 * A prova de vida pela API (ADR-0019 e ADR-0020): o desafio sorteado e
 * julgado no servidor, os quadros em tempo real, o cadastro em duas provas e
 * a marcação pelo rosto na fila do estabelecimento. A câmera é a de teste: a
 * cabeça segue o que a prova pede, e a sessão do domínio julga de verdade.
 */
public sealed class ProvaDeVidaPelaApiTests(ApiDeTestes api) : IClassFixture<ApiDeTestes>
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task O_joao_cadastra_o_rosto_em_duas_provas_e_marca_pelo_rosto_com_a_hora_da_fila()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        CamerasDeTeste.Diante(DianteDaCamera.Joao);
        await ProvasNaApi.Autorizar(cenario.Joao);

        var cadastro = await ProvasNaApi.Fazer(cenario.Joao, new { finalidade = "Cadastro" }, Exemplos.Em(23, 7, 10));
        var marcacao = await ProvasNaApi.Fazer(
            cenario.Joao,
            new { finalidade = "Marcacao", estabelecimento = cenario.Obra, coletor = "AplicativoMovel" },
            Exemplos.Em(23, 7, 58, 50));

        Assert.Equal("Concluida", cadastro.GetProperty("situacao").GetString());
        Assert.Equal(2, cadastro.GetProperty("prova").GetInt32());
        Assert.Equal(2, cadastro.GetProperty("provas").GetInt32());
        Assert.StartsWith("2026-11-23T10:1", cadastro.GetProperty("cadastro").GetProperty("cadastradoEm").GetString(), StringComparison.Ordinal);

        // A prova de marcação começa às 7h58m50s e dura uns 5 segundos: a hora é a da fila, já no minuto seguinte.
        var feita = marcacao.GetProperty("marcacao");
        Assert.Equal("Concluida", marcacao.GetProperty("situacao").GetString());
        Assert.Equal("João da Silva", feita.GetProperty("trabalhador").GetString());
        Assert.Equal(4, feita.GetProperty("nsr").GetInt64());
        Assert.Equal("2026-11-23T07:58-03:00", feita.GetProperty("marcadaEm").GetString());
        Assert.Equal($"/api/estabelecimentos/{cenario.Obra}/marcacoes/4/comprovante", feita.GetProperty("comprovante").GetString());

        var gravada = Assert.IsType<MarcacaoDePonto>((await cenario.Empresa.Registros.Operacoes(cenario.Obra, 4, cancelamento: Cancelamento))[0]);
        Assert.Equal(MeioDeIdentificacao.Rosto, gravada.Meio);
        Assert.Equal(Coletor.AplicativoMovel, gravada.Coletor);
        Assert.Equal(feita.GetProperty("hash").GetString(), gravada.Hash);
    }

    [Fact]
    public async Task A_hora_da_marcacao_pelo_rosto_e_a_da_fila_e_nao_a_do_ultimo_quadro()
    {
        /*
         * A prova abre às 7h59m53,5s. A cabeça faz os três movimentos — de 2
         * a 6 segundos, conforme o desafio sorteado — e volta de frente, mas
         * o teste segura o rosto do fim até o quadro das 7h59m59,9s. Esse
         * quadro chega às 8h00m00,3s: o último quadro é das 7h59, a fila já
         * está nas 8h, e a marcação é das 8h (ADR-0019).
         */
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.CadastrarOJoao(cenario);
        var fim = new FimSegurado();
        CamerasDeTeste.Diante(DianteDaCamera.Joao with { Fim = fim });
        var inicio = Exemplos.Em(23, 7, 59, 53) + TimeSpan.FromMilliseconds(500);
        var ultimoQuadro = Exemplos.Em(23, 7, 59, 59) + TimeSpan.FromMilliseconds(900);

        RelogioDeTeste.Acertar(inicio);
        var estado = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", estabelecimento = cenario.Obra, coletor = "Navegador" }, Cancelamento)).Ler<JsonElement>();
        var quadros = estado.GetProperty("quadros").GetString()!;
        var em = 0L;

        while (estado.GetProperty("situacao").GetString() == "EmAndamento")
        {
            em += 100;
            var tirado = inicio + TimeSpan.FromMilliseconds(em);
            Assert.True(tirado <= ultimoQuadro, "Os movimentos não terminaram antes das 7h59m59,9s.");

            fim.Liberado = tirado == ultimoQuadro;
            RelogioDeTeste.Acertar(fim.Liberado ? ultimoQuadro + TimeSpan.FromMilliseconds(400) : tirado + TimeSpan.FromMilliseconds(40));
            estado = await (await cenario.Joao.PostAsync(quadros, ProvasNaApi.Formulario([em]), Cancelamento)).Ler<JsonElement>();
        }

        // O último quadro foi tirado antes das 8h, e chegou depois delas.
        Assert.Equal(ultimoQuadro, inicio + TimeSpan.FromMilliseconds(em));
        Assert.Equal("Concluida", estado.GetProperty("situacao").GetString());
        Assert.Equal("2026-11-23T08:00-03:00", estado.GetProperty("marcacao").GetProperty("marcadaEm").GetString());
    }

    [Fact]
    public async Task No_quiosque_o_rosto_marca_pelo_cpf_digitado_como_dispositivo_eletronico()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.CadastrarOJoao(cenario);
        CamerasDeTeste.Diante(DianteDaCamera.Joao);

        var estado = await ProvasNaApi.Fazer(api.Quiosque(cenario.Empresa.Id, cenario.Obra), new { finalidade = "Marcacao", cpf = "529.982.247-25" }, Exemplos.Em(23, 7, 58));

        Assert.Equal("Concluida", estado.GetProperty("situacao").GetString());
        Assert.Equal("João da Silva", estado.GetProperty("marcacao").GetProperty("trabalhador").GetString());

        var gravada = Assert.IsType<MarcacaoDePonto>((await cenario.Empresa.Registros.Operacoes(cenario.Obra, 4, cancelamento: Cancelamento))[0]);
        Assert.Equal(Coletor.DispositivoEletronico, gravada.Coletor);
        Assert.Equal(MeioDeIdentificacao.Rosto, gravada.Meio);
    }

    [Fact]
    public async Task No_quiosque_toda_falha_de_identificacao_tem_a_mesma_mensagem_e_nada_e_gravado()
    {
        /*
         * A Maria não autorizou; o rosto da Maria no CPF do João não confere;
         * o CPF do gestor não é de ninguém da obra. O quiosque diz o mesmo
         * para os três, e não conta quem tem biometria.
         */
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.CadastrarOJoao(cenario);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);

        CamerasDeTeste.Diante(DianteDaCamera.Maria);
        var semAutorizacao = await ProvasNaApi.Fazer(quiosque, new { finalidade = "Marcacao", cpf = "111.444.777-35" }, Exemplos.Em(23, 7, 50));
        var outroRosto = await ProvasNaApi.Fazer(quiosque, new { finalidade = "Marcacao", cpf = "529.982.247-25" }, Exemplos.Em(23, 7, 51));
        var ninguem = await ProvasNaApi.Fazer(quiosque, new { finalidade = "Marcacao", cpf = "390.533.447-05" }, Exemplos.Em(23, 7, 52));

        foreach (var estado in new[] { semAutorizacao, outroRosto, ninguem })
        {
            Assert.Equal("Recusada", estado.GetProperty("situacao").GetString());
            Assert.Equal(ProvaDeVidaRotas.RostoNaoConfirmou, estado.GetProperty("mensagem").GetString());
            Assert.Equal(JsonValueKind.Null, estado.GetProperty("marcacao").ValueKind);
        }

        Assert.Equal(3, (await cenario.Empresa.Registros.Operacoes(cenario.Obra, cancelamento: Cancelamento)).Count);
    }

    [Fact]
    public async Task No_aparelho_a_prova_so_abre_se_puder_dar_em_alguma_coisa_e_diz_o_que_falta()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 0));
        var marcar = new { finalidade = "Marcacao", estabelecimento = cenario.Obra, coletor = "AplicativoMovel" };

        var semAutorizacao = await (await cenario.Maria.PostAsJsonAsync("/api/provas-de-vida", marcar, Cancelamento)).Problema(422);
        await ProvasNaApi.Autorizar(cenario.Joao);
        var semRosto = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", marcar, Cancelamento)).Problema(422);
        var comCpf = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Cadastro", cpf = "111.444.777-35" }, Cancelamento)).Problema(422);
        var cadastroNaObra = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Cadastro", estabelecimento = cenario.Obra }, Cancelamento)).Problema(422);
        var semOnde = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", coletor = "Navegador" }, Cancelamento)).Problema(422);
        var outraObra = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", estabelecimento = Guid.CreateVersion7(), coletor = "Navegador" }, Cancelamento)).Problema(404);

        Assert.Equal("Você não tem autorização biométrica vigente: autorize no aplicativo, ou marque pelo código pessoal.", semAutorizacao.GetProperty("detail").GetString());
        Assert.Equal("Você ainda não cadastrou o rosto: cadastre no aplicativo, ou marque pelo código pessoal.", semRosto.GetProperty("detail").GetString());
        Assert.Equal("A prova de vida é de quem está com o token: o pedido não leva CPF.", comCpf.GetProperty("detail").GetString());
        Assert.Equal("O cadastro do rosto vale para a empresa inteira: o pedido não diz estabelecimento nem coletor.", cadastroNaObra.GetProperty("detail").GetString());
        Assert.Equal("Para marcar, o pedido diz em qual estabelecimento.", semOnde.GetProperty("detail").GetString());
        Assert.EndsWith("não está cadastrado nesta empresa.", outraObra.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_quiosque_so_abre_a_prova_de_marcacao_com_o_cpf_e_sem_dizer_onde()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);

        var cadastro = await (await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Cadastro", cpf = "529.982.247-25" }, Cancelamento)).Problema(422);
        var onde = await (await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "529.982.247-25", estabelecimento = cenario.Obra }, Cancelamento)).Problema(422);
        var semCpf = await (await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao" }, Cancelamento)).Problema(422);
        var cpfErrado = await (await quiosque.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "529.982.247-26" }, Cancelamento)).Problema(422);

        Assert.StartsWith("No quiosque, a prova de vida é só para marcar o ponto", cadastro.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("O quiosque marca no estabelecimento dele", onde.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal("No quiosque, o trabalhador diz o CPF antes da prova de vida.", semCpf.GetProperty("detail").GetString());
        Assert.Equal("O CPF 529.982.247-26 não confere: os dígitos verificadores não batem com o número.", cpfErrado.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_foto_girada_e_o_retrato_parado_sao_recusados_e_nao_marcam()
    {
        /*
         * A foto do João, girada como uma cabeça: o papel gira, mas o nariz
         * desenhado nele não sai do plano, e o movimento não conta. Esgota o
         * tempo, como o retrato parado. As fotos curvadas e dobradas, que
         * chegam a fazer os movimentos, estão no ensaio da Parte 3.
         */
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.CadastrarOJoao(cenario);
        var quiosque = api.Quiosque(cenario.Empresa.Id, cenario.Obra);

        CamerasDeTeste.Diante(DianteDaCamera.Joao with { Foto = true });
        var foto = await ProvasNaApi.Fazer(quiosque, new { finalidade = "Marcacao", cpf = "52998224725" }, Exemplos.Em(23, 7, 50));
        CamerasDeTeste.Diante(DianteDaCamera.Joao with { Parado = true });
        var parado = await ProvasNaApi.Fazer(quiosque, new { finalidade = "Marcacao", cpf = "52998224725" }, Exemplos.Em(23, 7, 52));

        foreach (var recusada in new[] { foto, parado })
        {
            Assert.Equal("Recusada", recusada.GetProperty("situacao").GetString());
            Assert.Equal(MensagensDaRecusa.Da(MotivoDaRecusa.TempoEsgotado), recusada.GetProperty("mensagem").GetString());
        }

        Assert.Equal(3, (await cenario.Empresa.Registros.Operacoes(cenario.Obra, cancelamento: Cancelamento)).Count);
    }

    [Fact]
    public async Task A_prova_mostra_a_instrucao_e_a_seta_do_movimento_pedido()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        CamerasDeTeste.Diante(DianteDaCamera.Joao);
        await ProvasNaApi.Autorizar(cenario.Joao);

        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 10));
        var aberta = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Cadastro" }, Cancelamento)).Ler<JsonElement>();
        RelogioDeTeste.Acertar(Exemplos.Em(23, 7, 10) + TimeSpan.FromMilliseconds(150));
        var primeiro = await (await cenario.Joao.PostAsync(aberta.GetProperty("quadros").GetString(), ProvasNaApi.Formulario([100]), Cancelamento)).Ler<JsonElement>();

        Assert.Equal("EmAndamento", aberta.GetProperty("situacao").GetString());
        Assert.Equal(Instrucoes.OlheParaACamera, aberta.GetProperty("instrucao").GetString());
        Assert.Equal(JsonValueKind.Null, aberta.GetProperty("movimento").ValueKind);
        Assert.Equal(ProvaDeVidaRotas.QuadrosPorSegundo, aberta.GetProperty("quadrosPorSegundo").GetInt32());
        Assert.Equal(ProvaDeVidaRotas.LadoMaximo, aberta.GetProperty("ladoMaximo").GetInt32());
        Assert.Equal(1, aberta.GetProperty("prova").GetInt32());

        var movimento = Enum.Parse<Movimento>(primeiro.GetProperty("movimento").GetString()!);
        Assert.Equal(Instrucoes.Do(movimento), primeiro.GetProperty("instrucao").GetString());
    }

    [Fact]
    public async Task A_camera_que_trava_no_meio_da_prova_retoma_com_o_aviso_e_o_cadastro_sai()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        CamerasDeTeste.Diante(DianteDaCamera.Joao);
        await ProvasNaApi.Autorizar(cenario.Joao);
        var inicio = Exemplos.Em(23, 7, 10);

        RelogioDeTeste.Acertar(inicio);
        var estado = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Cadastro" }, Cancelamento)).Ler<JsonElement>();
        var quadros = estado.GetProperty("quadros").GetString()!;
        var avisos = new List<string?>();
        var em = 0L;

        // De 100 em 100 ms, menos uma vez: meio segundo sem quadro, depois do quinto.
        while (estado.GetProperty("situacao").GetString() == "EmAndamento" && em < 60_000)
        {
            em += em == 500 ? 500 : 100;
            RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(em + 40));
            estado = await (await cenario.Joao.PostAsync(quadros, ProvasNaApi.Formulario([em]), Cancelamento)).Ler<JsonElement>();

            if (estado.TryGetProperty("aviso", out var aviso))
            {
                avisos.Add(aviso.GetString());
            }
        }

        // As duas provas do cadastro passam: a primeira, depois de retomar.
        Assert.Contains(AvisosDaProva.CameraTravou, avisos);
        Assert.Equal("Concluida", estado.GetProperty("situacao").GetString());
        Assert.Equal(2, estado.GetProperty("prova").GetInt32());
    }

    [Fact]
    public async Task Os_quadros_tem_de_chegar_em_tempo_real()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.Autorizar(cenario.Joao);
        var inicio = Exemplos.Em(23, 7, 30);

        // Um quadro "tirado" 5 segundos depois da abertura chega 1 segundo depois dela: não veio de uma câmera.
        var noFuturo = await Abrir(cenario, inicio);
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromSeconds(1));
        var adiantado = await (await cenario.Joao.PostAsync(noFuturo, ProvasNaApi.Formulario([5000]), Cancelamento)).Ler<JsonElement>();

        // Um quadro tirado aos 100 ms chega 5 segundos depois.
        var atrasado = await Abrir(cenario, inicio + TimeSpan.FromMinutes(1));
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(5));
        var lento = await (await cenario.Joao.PostAsync(atrasado, ProvasNaApi.Formulario([100]), Cancelamento)).Ler<JsonElement>();

        Assert.Equal("Recusada", adiantado.GetProperty("situacao").GetString());
        Assert.Equal(SessaoNaCamera.NoFuturo, adiantado.GetProperty("mensagem").GetString());
        Assert.Equal("Recusada", lento.GetProperty("situacao").GetString());
        Assert.Equal(SessaoNaCamera.Atrasados, lento.GetProperty("mensagem").GetString());

        // A prova recusada saiu da memória.
        await (await cenario.Joao.PostAsync(noFuturo, ProvasNaApi.Formulario([5100]), Cancelamento)).Problema(404);
    }

    [Fact]
    public async Task Os_quadros_fora_de_ordem_ou_fora_do_formato_sao_recusados_sem_derrubar_a_prova()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.Autorizar(cenario.Joao);
        var inicio = Exemplos.Em(23, 7, 40);
        var quadros = await Abrir(cenario, inicio);
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(500));

        async Task<string?> Recusa(HttpContent conteudo) =>
            (await (await cenario.Joao.PostAsync(quadros, conteudo, Cancelamento)).Problema(400)).GetProperty("detail").GetString();

        var foraDeOrdem = await Recusa(ProvasNaApi.Formulario([200, 100]));
        var naoEImagem = await Recusa(ProvasNaApi.Formulario([100], "não é imagem"u8.ToArray()));
        var semQuadros = await Recusa(new MultipartFormDataContent { { new StringContent("100"), "em" } });
        var demais = await Recusa(ProvasNaApi.Formulario(Enumerable.Range(1, 11).Select(i => i * 10L)));
        var json = await cenario.Joao.PostAsync(quadros, JsonContent.Create(new { em = 100 }), Cancelamento);

        var comCampoAMais = ProvasNaApi.Formulario([100]);
        comCampoAMais.Add(new StringContent("2026-11-23T07:40:00-03:00"), "hora");
        var campoAMais = await Recusa(comCampoAMais);

        var semTempo = new MultipartFormDataContent { { new ByteArrayContent(CamerasDeTeste.Quadro), "quadro", "q.jpg" } };
        var faltaTempo = await Recusa(semTempo);

        Assert.Equal("O quadro 2 não é posterior ao anterior: os quadros vêm na ordem em que a câmera os tirou.", foraDeOrdem);
        Assert.Equal("Um dos quadros não é uma imagem JPEG, PNG ou WebP.", naoEImagem);
        Assert.Equal("Cada pedido leva de 1 a 10 quadros; vieram 0.", semQuadros);
        Assert.Equal("Cada pedido leva de 1 a 10 quadros; vieram 11.", demais);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, json.StatusCode);
        Assert.Equal("O formulário dos quadros só tem os campos \"quadro\" e \"em\".", campoAMais);
        Assert.Equal("Cada quadro leva o seu tempo: um campo \"em\" para cada \"quadro\", na mesma ordem.", faltaTempo);

        // A prova continua: o quadro seguinte, em ordem, é aceito.
        var depois = await (await cenario.Joao.PostAsync(quadros, ProvasNaApi.Formulario([400]), Cancelamento)).Ler<JsonElement>();
        Assert.Equal("EmAndamento", depois.GetProperty("situacao").GetString());
    }

    [Fact]
    public async Task A_prova_e_so_de_quem_a_abriu_e_some_quando_e_cancelada_vence_ou_outra_e_aberta()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        await ProvasNaApi.Autorizar(cenario.Joao);
        await ProvasNaApi.Autorizar(cenario.Maria);
        var inicio = Exemplos.Em(23, 8, 0);

        // A Maria não manda quadros para a prova do João, nem um quiosque, nem outro aparelho.
        var doJoao = await Abrir(cenario, inicio);
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(150));
        await (await cenario.Maria.PostAsync(doJoao, ProvasNaApi.Formulario([100]), Cancelamento)).Problema(404);
        await (await api.Quiosque(cenario.Empresa.Id, cenario.Obra).PostAsync(doJoao, ProvasNaApi.Formulario([100]), Cancelamento)).Problema(404);

        // Cancelada, some.
        var id = doJoao.Split('/')[3];
        Cenario.Esperar(HttpStatusCode.NoContent, await cenario.Joao.DeleteAsync($"/api/provas-de-vida/{id}", Cancelamento));
        await (await cenario.Joao.PostAsync(doJoao, ProvasNaApi.Formulario([100]), Cancelamento)).Problema(404);

        // Quinze segundos sem quadro, vence.
        var esquecida = await Abrir(cenario, inicio + TimeSpan.FromMinutes(1));
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMinutes(1) + ProvasEmAndamento.MaximoSemQuadros + TimeSpan.FromMilliseconds(1));
        var vencida = await (await cenario.Joao.PostAsync(esquecida, ProvasNaApi.Formulario([15_001]), Cancelamento)).Problema(404);

        // Quem abre outra perde a anterior: o aparelho recomeçou.
        var primeira = await Abrir(cenario, inicio + TimeSpan.FromMinutes(2));
        await Abrir(cenario, inicio + TimeSpan.FromMinutes(2));
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMinutes(2) + TimeSpan.FromMilliseconds(150));
        await (await cenario.Joao.PostAsync(primeira, ProvasNaApi.Formulario([100]), Cancelamento)).Problema(404);

        Assert.Equal("Esta prova de vida passou do tempo e foi encerrada. Comece outra.", vencida.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Dois_quiosques_da_mesma_obra_fazem_provas_ao_mesmo_tempo_cada_um_a_sua()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        var portaria = api.Quiosque(cenario.Empresa.Id, cenario.Obra, "tablet-da-portaria");
        var almoxarifado = api.Quiosque(cenario.Empresa.Id, cenario.Obra, "tablet-do-almoxarifado");
        var inicio = Exemplos.Em(23, 8, 0);

        RelogioDeTeste.Acertar(inicio);
        var naPortaria = (await (await portaria.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "52998224725" }, Cancelamento)).Ler<JsonElement>()).GetProperty("quadros").GetString();
        var noAlmoxarifado = (await (await almoxarifado.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Marcacao", cpf = "11144477735" }, Cancelamento)).Ler<JsonElement>()).GetProperty("quadros").GetString();
        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(150));

        Assert.Equal("EmAndamento", (await (await portaria.PostAsync(naPortaria, ProvasNaApi.Formulario([100]), Cancelamento)).Ler<JsonElement>()).GetProperty("situacao").GetString());
        Assert.Equal("EmAndamento", (await (await almoxarifado.PostAsync(noAlmoxarifado, ProvasNaApi.Formulario([100]), Cancelamento)).Ler<JsonElement>()).GetProperty("situacao").GetString());
        await (await almoxarifado.PostAsync(naPortaria, ProvasNaApi.Formulario([200]), Cancelamento)).Problema(404);
    }

    [Fact]
    public async Task Revogada_a_biometria_no_meio_do_cadastro_o_rosto_nao_e_cadastrado()
    {
        var cenario = await Cenario.Montar(api, RelogioDeTeste.Acertar);
        CamerasDeTeste.Diante(DianteDaCamera.Joao);
        await ProvasNaApi.Autorizar(cenario.Joao);
        var inicio = Exemplos.Em(23, 7, 10);
        var quadros = await Abrir(cenario, inicio);

        RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(50));
        Cenario.Esperar(HttpStatusCode.OK, await cenario.Joao.DeleteAsync("/api/biometria/autorizacao", Cancelamento));

        var em = 0L;
        JsonElement estado;

        do
        {
            em += 100;
            RelogioDeTeste.Acertar(inicio + TimeSpan.FromMilliseconds(em + 40));
            estado = await (await cenario.Joao.PostAsync(quadros, ProvasNaApi.Formulario([em]), Cancelamento)).Ler<JsonElement>();
        }
        while (estado.GetProperty("situacao").GetString() == "EmAndamento");

        Assert.Equal("Recusada", estado.GetProperty("situacao").GetString());
        Assert.Equal("Sem autorização biométrica vigente, o rosto não é cadastrado.", estado.GetProperty("mensagem").GetString());
    }

    /// <summary>O João abre uma prova de cadastro no instante dado e devolve o endereço dos quadros.</summary>
    private static async Task<string> Abrir(Cenario cenario, DateTimeOffset em)
    {
        RelogioDeTeste.Acertar(em);
        var aberta = await (await cenario.Joao.PostAsJsonAsync("/api/provas-de-vida", new { finalidade = "Cadastro" }, Cancelamento)).Ler<JsonElement>();

        return aberta.GetProperty("quadros").GetString()!;
    }
}
