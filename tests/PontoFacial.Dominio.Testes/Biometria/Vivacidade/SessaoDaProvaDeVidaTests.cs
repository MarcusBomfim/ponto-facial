using PontoFacial.Dominio.Biometria.Vivacidade;
using PontoFacial.Dominio.Comum;

namespace PontoFacial.Dominio.Testes.Biometria.Vivacidade;

public sealed class SessaoDaProvaDeVidaTests
{
    private static readonly Desafio EsquerdaCimaDireita = Desafio.De([Movimento.Esquerda, Movimento.Cima, Movimento.Direita]);

    private static readonly Desafio SoParaOsLados = Desafio.De([Movimento.Esquerda, Movimento.Direita, Movimento.Esquerda]);

    [Fact]
    public void Quem_segue_o_desafio_com_o_rosto_passa_com_os_dois_vetores()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        var prova = Cenas.Rodar(sessao, Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo));

        Assert.True(prova.Aprovada);
        Assert.Null(prova.Motivo);
        Assert.Null(prova.Mensagem);
        Assert.Equal([Movimento.Esquerda, Movimento.Cima, Movimento.Direita], prova.Movimentos.Select(feito => feito.Movimento));
        Assert.Same(Cenas.RostoDoComeco, prova.ModeloInicial);
        Assert.Same(Cenas.RostoDoFim, prova.ModeloFinal);
        Assert.InRange(prova.MenorRelevo!.Value, Cenas.RelevoVerticalDaCabeca - 0.05, Cenas.RelevoVerticalDaCabeca + 0.05);
        Assert.All(prova.Movimentos, feito => Assert.True(feito.QuadrosMedidos >= 3));
    }

    [Fact]
    public void A_prova_guarda_o_instante_do_comeco_e_o_do_ultimo_quadro()
    {
        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo);

        var prova = Cenas.Rodar(Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita), quadros);

        Assert.Equal(Cenas.Quadro(0), prova.Inicio);
        Assert.Equal(quadros[^1].Em, prova.Em);
    }

    [Fact]
    public void A_foto_inclinada_na_diagonal_faz_os_movimentos_e_e_recusada_pelo_relevo()
    {
        /*
         * O atacante mais esperto com uma foto plana: inclina na diagonal, e o
         * cisalhamento faz o nariz andar para o lado pedido. Os três
         * movimentos passam; o relevo, não.
         */
        static (double, double) Diagonal(Movimento movimento) => movimento == Movimento.Esquerda ? (40, -35) : (-40, -35);

        var prova = Cenas.Rodar(Cenas.Iniciar(Cenas.Foto, SoParaOsLados), Cenas.Seguindo(Cenas.Foto, SoParaOsLados, Diagonal));

        Assert.False(prova.Aprovada);
        Assert.Equal(MotivoDaRecusa.SemRelevo, prova.Motivo);
        Assert.Equal(3, prova.Movimentos.Count);
        Assert.Equal(0, prova.MenorRelevo!.Value, 6);
        Assert.Null(prova.ModeloInicial);
        Assert.Null(prova.ModeloFinal);
        Assert.Equal("Não foi possível confirmar o rosto. Tente de novo ou marque pelo código pessoal.", prova.Mensagem);
    }

    [Fact]
    public void A_foto_curvada_faz_os_movimentos_e_e_recusada_pelo_relevo()
    {
        var prova = Cenas.Rodar(
            Cenas.Iniciar(Cenas.CurvadaNaVertical(40), SoParaOsLados),
            Cenas.Seguindo(Cenas.CurvadaNaVertical(40), SoParaOsLados, movimento => movimento == Movimento.Esquerda ? (50, 0) : (-50, 0)));

        Assert.Equal(MotivoDaRecusa.SemRelevo, prova.Motivo);
        Assert.InRange(prova.MenorRelevo!.Value, -0.05, 0.05);
    }

    [Fact]
    public void A_foto_plana_nao_consegue_olhar_para_cima()
    {
        /*
         * Inclinar a foto para trás não leva o nariz para perto dos olhos: a
         * proporção entre os pontos de uma reta não muda no plano. O
         * movimento nunca acontece, e o tempo acaba.
         */
        var prova = Cenas.Rodar(
            Cenas.Iniciar(Cenas.Foto, EsquerdaCimaDireita),
            Cenas.Seguindo(Cenas.Foto, EsquerdaCimaDireita, movimento => movimento == Movimento.Esquerda ? (40, -35) : (0, -40))
                .Concat(Enumerable.Range(71, 100).Select(numero => new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Foto, 0, -40)))));

        Assert.Equal(MotivoDaRecusa.TempoEsgotado, prova.Motivo);
        Assert.Single(prova.Movimentos);
        Assert.Null(prova.MenorRelevo);
    }

    [Fact]
    public void A_foto_parada_nao_faz_movimento_nenhum_e_o_tempo_acaba()
    {
        var sessao = Cenas.Iniciar(Cenas.Foto, EsquerdaCimaDireita);
        var parada = Enumerable.Range(1, 200).Select(numero => new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Foto)));

        var prova = Cenas.Rodar(sessao, parada);

        Assert.Equal(MotivoDaRecusa.TempoEsgotado, prova.Motivo);
        Assert.Empty(prova.Movimentos);
        Assert.True(prova.Em - prova.Inicio > SessaoDaProvaDeVida.TempoPorMovimento);
        Assert.True(prova.Em - prova.Inicio <= SessaoDaProvaDeVida.TempoPorMovimento + TimeSpan.FromSeconds(1 / 15.0));
    }

    [Fact]
    public void Ir_para_o_lado_errado_recusa_na_hora()
    {
        var invertido = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, movimento => movimento == Movimento.Esquerda ? (-30, 0) : Cenas.Obedecendo(movimento));

        var prova = Cenas.Rodar(Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita), invertido);

        Assert.Equal(MotivoDaRecusa.MovimentoTrocado, prova.Motivo);
        Assert.Empty(prova.Movimentos);
        Assert.Equal("O rosto virou para outro lado. Tente de novo, seguindo a instrução da tela.", prova.Mensagem);
    }

    [Fact]
    public void Um_video_gravado_em_outra_ordem_erra_o_desafio()
    {
        /*
         * A gravação de uma pessoa de verdade tem relevo; o que a derruba é a
         * ordem sorteada. Gravada em esquerda, direita, cima, ela erra o
         * segundo movimento de quem pede esquerda, cima, direita.
         */
        var gravado = Desafio.De([Movimento.Esquerda, Movimento.Direita, Movimento.Cima]);

        var prova = Cenas.Rodar(Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita), Cenas.Seguindo(Cenas.Cabeca, gravado, Cenas.Obedecendo));

        Assert.Equal(MotivoDaRecusa.MovimentoTrocado, prova.Motivo);
        Assert.Single(prova.Movimentos);
    }

    [Fact]
    public void Perder_o_rosto_no_meio_retoma_o_movimento_com_o_rosto_de_frente_do_comeco()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        // O primeiro movimento inteiro e o começo do segundo, levantando o rosto.
        foreach (var quadro in Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo).Take(29))
        {
            sessao.Registrar(quadro);
        }

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(30), null));

        Assert.False(sessao.Terminou);
        Assert.True(sessao.Retomando);
        Assert.True(sessao.PedeModelo);
        Assert.Null(sessao.MovimentoPedido);
        Assert.Equal(Instrucoes.VolteParaAFrente, sessao.Instrucao);
        Assert.Equal(AvisosDaProva.Retomando, sessao.Aviso);

        // O rosto de frente, com o vetor de quem começou: o segundo movimento recomeça do zero.
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(31), Cenas.Ver(Cenas.Cabeca), Cenas.RostoDoComeco));

        Assert.False(sessao.Retomando);
        Assert.Equal(Movimento.Cima, sessao.MovimentoPedido);
        Assert.Null(sessao.Aviso);

        var prova = Cenas.Rodar(sessao, Cenas.Seguindo(Cenas.Cabeca, [Movimento.Cima, Movimento.Direita], Cenas.Obedecendo, primeiro: 32));

        Assert.True(prova.Aprovada);
        Assert.Equal([Movimento.Esquerda, Movimento.Cima, Movimento.Direita], prova.Movimentos.Select(feito => feito.Movimento));
        Assert.Equal(1, prova.Retomadas);
    }

    [Fact]
    public void Um_buraco_entre_dois_quadros_retoma_porque_a_camera_travou()
    {
        /*
         * Num buraco de um terço de segundo cabe trocar a foto, e o
         * acompanhamento não garante mais que é o mesmo rosto: a prova retoma
         * do rosto de frente, conferido pelo vetor.
         */
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        foreach (var quadro in Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo).Take(20))
        {
            sessao.Registrar(quadro);
        }

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(21) + TimeSpan.FromMilliseconds(300), Cenas.Ver(Cenas.Cabeca, 9)));

        Assert.True(sessao.Retomando);
        Assert.Equal(AvisosDaProva.CameraTravou, sessao.Aviso);

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(27), Cenas.Ver(Cenas.Cabeca), Cenas.RostoDoFim));
        var prova = Cenas.Rodar(sessao, Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita.Movimentos, Cenas.Obedecendo, primeiro: 28));

        Assert.True(prova.Aprovada);
        Assert.Equal(1, prova.Retomadas);
    }

    [Fact]
    public void Na_retomada_outro_rosto_recusa()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1), Cenas.Ver(Cenas.Cabeca, 3)));
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(2), null));

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(3), Cenas.Ver(Cenas.Cabeca), Cenas.OutroRosto));

        Assert.Equal(MotivoDaRecusa.RostoPerdido, sessao.Resultado!.Motivo);
        Assert.Equal(1, sessao.Resultado.Retomadas);
    }

    [Fact]
    public void Na_retomada_o_rosto_virado_ou_sem_vetor_nao_serve_e_o_tempo_para_voltar_e_de_cinco_segundos()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1) + TimeSpan.FromMilliseconds(300), Cenas.Ver(Cenas.Cabeca, 3)));

        // Até os cinco segundos, a 15 quadros por segundo: virado com o vetor, de frente sem o vetor, ninguém.
        for (var numero = 6; numero <= 80; numero++)
        {
            sessao.Registrar((numero % 3) switch
            {
                0 => new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Cabeca, 25), Cenas.RostoDoComeco),
                1 => new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Cabeca)),
                _ => new QuadroDaCamera(Cenas.Quadro(numero), null),
            });
        }

        Assert.True(sessao.Retomando);

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(81), null));

        // A recusa é pelo motivo da retomada: a câmera travou, e a pessoa não voltou.
        Assert.Equal(MotivoDaRecusa.QuadrosEspacados, sessao.Resultado!.Motivo);
    }

    [Fact]
    public void Depois_da_retomada_o_movimento_tem_o_tempo_inteiro()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1), null));

        // Quase cinco segundos para voltar, e mais um e meio de frente antes de virar.
        for (var numero = 2; numero <= 74; numero++)
        {
            sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(numero), null));
        }

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(75), Cenas.Ver(Cenas.Cabeca), Cenas.RostoDoComeco));

        for (var numero = 76; numero <= 97; numero++)
        {
            sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Cabeca)));
        }

        var prova = Cenas.Rodar(sessao, Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita.Movimentos, Cenas.Obedecendo, primeiro: 98));

        Assert.True(prova.Aprovada);
        Assert.Equal(1, prova.Retomadas);
    }

    [Fact]
    public void Depois_da_retomada_os_movimentos_se_medem_do_rosto_de_frente_onde_ele_voltou()
    {
        /*
         * A pessoa volta mais perto da câmera, mais para o canto e com a
         * cabeça deitada de lado: a referência é o rosto de frente da
         * retomada, e não o do começo.
         */
        static PontosDoRosto Noutro(PontosDoRosto pontos)
        {
            var (seno, cosseno) = Math.SinCos(25 * Math.PI / 180);

            return PontosDoRosto.De([.. pontos.Todos.Select(ponto => new PontoNaImagem(
                100 + (1.4 * ((cosseno * ponto.X) - (seno * ponto.Y))),
                60 + (1.4 * ((seno * ponto.X) + (cosseno * ponto.Y)))))]);
        }

        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1), null));
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(2), Noutro(Cenas.Ver(Cenas.Cabeca)), Cenas.RostoDoComeco));

        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita.Movimentos, Cenas.Obedecendo, primeiro: 3)
            .Select(quadro => quadro with { Pontos = Noutro(quadro.Pontos!) });
        var prova = Cenas.Rodar(sessao, quadros);

        Assert.True(prova.Aprovada);
        Assert.Equal(1, prova.Retomadas);
    }

    [Fact]
    public void Sao_duas_retomadas_e_a_terceira_perda_recusa()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        for (var vez = 0; vez < SessaoDaProvaDeVida.RetomadasMaximas; vez++)
        {
            sessao.Registrar(new QuadroDaCamera(Cenas.Quadro((2 * vez) + 1), null));
            sessao.Registrar(new QuadroDaCamera(Cenas.Quadro((2 * vez) + 2), Cenas.Ver(Cenas.Cabeca), Cenas.RostoDoComeco));
            Assert.False(sessao.Terminou);
        }

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(5), null));

        Assert.Equal(MotivoDaRecusa.RostoPerdido, sessao.Resultado!.Motivo);
        Assert.Equal(2, sessao.Resultado.Retomadas);
    }

    [Fact]
    public void Perder_o_rosto_no_fim_retoma_e_a_prova_termina_com_o_rosto_de_frente()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo);

        foreach (var quadro in quadros.SkipLast(1))
        {
            sessao.Registrar(quadro);
        }

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(70), null));
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(71), Cenas.Ver(Cenas.Cabeca), Cenas.RostoDoComeco));

        Assert.Equal(Instrucoes.OlheParaACamera, sessao.Instrucao);

        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(72), Cenas.Ver(Cenas.Cabeca), Cenas.RostoDoFim));

        Assert.True(sessao.Resultado!.Aprovada);
        Assert.Equal(3, sessao.Resultado.Movimentos.Count);
        Assert.Same(Cenas.RostoDoFim, sessao.Resultado.ModeloFinal);
    }

    [Fact]
    public void Quem_vira_demais_e_avisado_e_quem_obedece_nao()
    {
        var obediente = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        var avisos = new HashSet<string?>();

        foreach (var quadro in Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo))
        {
            obediente.Registrar(quadro);
            avisos.Add(obediente.Aviso);
        }

        Assert.True(obediente.Resultado!.Aprovada);
        Assert.Equal([null], avisos);

        // A 45°, a tela avisa; de volta à frente, o aviso sai.
        var exagerado = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, movimento => movimento == Movimento.Esquerda ? (45, 0) : Cenas.Obedecendo(movimento));
        var vistos = new List<string?>();

        foreach (var quadro in quadros.Take(23))
        {
            exagerado.Registrar(quadro);
            vistos.Add(exagerado.Aviso);
        }

        Assert.Contains(AvisosDaProva.VirouDemais, vistos);
        Assert.Null(vistos[^1]);
    }

    [Fact]
    public void Um_intervalo_de_um_quarto_de_segundo_ainda_vale()
    {
        var seguidos = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo);
        var folga = SessaoDaProvaDeVida.IntervaloMaximoEntreQuadros - (seguidos[20].Em - seguidos[19].Em);
        var quadros = seguidos.Select((quadro, i) => i >= 20 ? quadro with { Em = quadro.Em + folga } : quadro);

        Assert.True(Cenas.Rodar(Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita), quadros).Aprovada);
    }

    [Fact]
    public void Quem_vira_e_nao_volta_para_a_frente_esgota_o_tempo()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        var virado = Enumerable.Range(1, 120).Select(numero => new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Cabeca, Math.Min(30, numero * 3))));

        var prova = Cenas.Rodar(sessao, virado);

        Assert.Equal(MotivoDaRecusa.TempoEsgotado, prova.Motivo);
        Assert.Empty(prova.Movimentos);
    }

    [Fact]
    public void No_fim_a_sessao_pede_o_vetor_e_espera_por_ele()
    {
        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo);
        var final = quadros[^1];
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        foreach (var quadro in quadros.Take(quadros.Count - 1))
        {
            sessao.Registrar(quadro);
        }

        Assert.True(sessao.PedeModelo);
        Assert.Equal(Instrucoes.OlheParaACamera, sessao.Instrucao);

        sessao.Registrar(final with { Modelo = null });
        Assert.False(sessao.Terminou);

        sessao.Registrar(final with { Em = final.Em + TimeSpan.FromSeconds(1 / 15.0) });
        Assert.True(sessao.Resultado!.Aprovada);
        Assert.False(sessao.PedeModelo);
        Assert.Null(sessao.Instrucao);
    }

    [Fact]
    public void Sem_o_vetor_do_fim_o_tempo_acaba()
    {
        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo);
        var semVetor = quadros.Take(quadros.Count - 1)
            .Concat(Enumerable.Range(quadros.Count, 80).Select(numero => new QuadroDaCamera(Cenas.Quadro(numero), Cenas.Ver(Cenas.Cabeca))));

        var prova = Cenas.Rodar(Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita), semVetor);

        Assert.Equal(MotivoDaRecusa.TempoEsgotado, prova.Motivo);
        Assert.Equal(3, prova.Movimentos.Count);
    }

    [Fact]
    public void A_instrucao_acompanha_os_passos()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);
        var quadros = Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo);
        var vistas = new List<string?> { sessao.Instrucao };

        foreach (var quadro in quadros)
        {
            sessao.Registrar(quadro);

            if (vistas[^1] != sessao.Instrucao)
            {
                vistas.Add(sessao.Instrucao);
            }
        }

        Assert.Equal(
            [
                "Vire o rosto devagar para a sua esquerda.",
                Instrucoes.SegureAssim,
                Instrucoes.VolteParaAFrente,
                "Levante o rosto devagar, olhando para cima.",
                Instrucoes.SegureAssim,
                Instrucoes.VolteParaAFrente,
                "Vire o rosto devagar para a sua direita.",
                Instrucoes.SegureAssim,
                Instrucoes.VolteParaAFrente,
                Instrucoes.OlheParaACamera,
                null,
            ],
            vistas);
    }

    [Fact]
    public void O_movimento_pedido_so_aparece_enquanto_e_para_ir()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        Assert.Equal(Movimento.Esquerda, sessao.MovimentoPedido);

        foreach (var quadro in Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo).Take(14))
        {
            sessao.Registrar(quadro);
        }

        Assert.Null(sessao.MovimentoPedido);
    }

    [Fact]
    public void Abaixo_do_criterio_o_rosto_de_verdade_e_recusado_e_o_relevo_fica_na_prova()
    {
        var exigente = CriterioDaProvaDeVida.De(0.9, "valor de teste");

        var prova = Cenas.Rodar(Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita, exigente), Cenas.Seguindo(Cenas.Cabeca, EsquerdaCimaDireita, Cenas.Obedecendo));

        Assert.Equal(MotivoDaRecusa.SemRelevo, prova.Motivo);
        Assert.InRange(prova.MenorRelevo!.Value, 0.35, 0.47);
        Assert.Same(exigente, prova.Criterio);
    }

    [Fact]
    public void A_prova_comeca_com_o_rosto_de_frente_e_com_o_vetor()
    {
        Assert.Equal(
            "A prova de vida começa com o rosto na imagem.",
            Assert.Throws<ExcecaoDeDominio>(() => SessaoDaProvaDeVida.Iniciar(EsquerdaCimaDireita, Cenas.Criterio, Cenas.MesmaPessoa, new QuadroDaCamera(Cenas.Quadro(0), null, Cenas.RostoDoComeco))).Message);

        Assert.Equal(
            "A prova de vida começa com o vetor do rosto de frente: é ele que diz de quem é a prova.",
            Assert.Throws<ExcecaoDeDominio>(() => SessaoDaProvaDeVida.Iniciar(EsquerdaCimaDireita, Cenas.Criterio, Cenas.MesmaPessoa, new QuadroDaCamera(Cenas.Quadro(0), Cenas.Ver(Cenas.Cabeca)))).Message);

        Assert.Equal(
            "A prova de vida começa com o rosto de frente para a câmera.",
            Assert.Throws<ExcecaoDeDominio>(() => SessaoDaProvaDeVida.Iniciar(EsquerdaCimaDireita, Cenas.Criterio, Cenas.MesmaPessoa, new QuadroDaCamera(Cenas.Quadro(0), Cenas.Ver(Cenas.Cabeca, 25), Cenas.RostoDoComeco))).Message);
    }

    [Fact]
    public void Os_quadros_chegam_em_ordem_e_nada_entra_depois_do_fim()
    {
        var sessao = Cenas.Iniciar(Cenas.Cabeca, EsquerdaCimaDireita);

        Assert.Throws<ArgumentException>(() => sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(0), Cenas.Ver(Cenas.Cabeca))));

        // Para o lado errado: a recusa é na hora.
        sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(1), Cenas.Ver(Cenas.Cabeca, -30)));

        Assert.True(sessao.Terminou);
        Assert.Throws<InvalidOperationException>(() => sessao.Registrar(new QuadroDaCamera(Cenas.Quadro(2), Cenas.Ver(Cenas.Cabeca))));
    }
}
