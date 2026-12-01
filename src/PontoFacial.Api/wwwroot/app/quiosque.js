// O quiosque da portaria (ADR-0020 e ADR-0021): o trabalhador digita o CPF e
// marca pelo rosto ou pelo código pessoal. Uma coisa por tela, o foco no
// título de cada uma, a instrução escrita, com seta e, se ligada, falada.

import { anunciar, criarApi, guardarToken, horaParaLer, lerToken, mascararCpf, mostrarTela } from "./api.js";
import { abrirCamera, fecharCamera, ProvaDeVida, setaDo } from "./camera.js";
import { montarTeclado } from "./teclado.js";
import { voz } from "./voz.js";

const $ = (id) => document.getElementById(id);

/** Quanto tempo cada tela espera sem uso antes de avisar que vai voltar ao começo. A prova de vida tem o tempo dela. */
const esperaPorTela = { "tela-meio": 60, "tela-codigo": 60, "tela-erro": 60, "tela-feito": 10 };

/** Depois do aviso, quanto falta para voltar: pelo menos 20 segundos para pedir mais tempo (WCAG 2.2.1). */
const segundosDoAviso = 20;

let api = null;
let cpf = "";
let fuso;
let telaAtual = "";
let prova = null;
let fluxo = null;

const inatividade = criarInatividade();

iniciar();

async function iniciar() {
    montarTeclado(document.querySelector("[data-teclado=cpf]"), $("cpf"), "Continuar");
    montarTeclado(document.querySelector("[data-teclado=codigo]"), $("codigo"), "Marcar");
    ligarEventos();

    const token = lerToken("quiosque");

    if (!token) {
        semAcesso();

        return;
    }

    api = criarApi(token);

    try {
        const quiosque = await api.get("/api/quiosque");
        $("local").textContent = quiosque.local;
        fuso = quiosque.fuso;
    } catch (erro) {
        semAcesso(erro.status === 401 || erro.status === 403
            ? "A credencial deste tablet venceu ou não vale. O RH cola uma nova."
            : erro.message);

        return;
    }

    mostrarRelogio();
    setInterval(mostrarRelogio, 1000);
    comeco();
}

function ligarEventos() {
    const botaoDeVoz = $("voz");
    botaoDeVoz.hidden = !voz.disponivel;
    botaoDeVoz.setAttribute("aria-pressed", String(voz.ligada));
    botaoDeVoz.addEventListener("click", () => {
        const ligada = voz.alternar();
        botaoDeVoz.setAttribute("aria-pressed", String(ligada));
        anunciar(ligada ? "As instruções vão ser faladas." : "As instruções não vão mais ser faladas.");
        voz.falar("As instruções vão ser faladas.");
    });

    $("cpf").addEventListener("input", (evento) => {
        evento.target.value = mascararCpf(evento.target.value);
        evento.target.removeAttribute("aria-invalid");
        $("cpf-erro").textContent = "";
        inatividade.armar(evento.target.value ? 60 : 0);
    });

    $("codigo").addEventListener("input", (evento) => {
        evento.target.value = evento.target.value.replace(/\D/g, "").slice(0, 6);
        evento.target.removeAttribute("aria-invalid");
        $("codigo-erro").textContent = "";
    });

    $("form-cpf").addEventListener("submit", (evento) => {
        evento.preventDefault();
        const digitos = $("cpf").value.replace(/\D/g, "");

        if (digitos.length !== 11) {
            recusarCampo("cpf", "O CPF tem 11 números. Confira e tente de novo.");

            return;
        }

        cpf = digitos;
        $("cpf-mostrado").textContent = `CPF ${mascararCpf(digitos)}`;
        mostrar("tela-meio", "Como você quer marcar? Pelo rosto, ou pelo código pessoal.");
    });

    $("pelo-rosto").addEventListener("click", peloRosto);
    $("erro-rosto").addEventListener("click", peloRosto);
    $("pelo-codigo").addEventListener("click", peloCodigo);
    $("erro-codigo").addEventListener("click", peloCodigo);
    $("cancelar-rosto").addEventListener("click", async () => {
        await prova?.cancelar();
        pararCamera();
        peloCodigo();
    });

    $("form-codigo").addEventListener("submit", marcarPeloCodigo);

    for (const botao of document.querySelectorAll("[data-comeco]")) {
        botao.addEventListener("click", comeco);
    }

    $("form-credencial").addEventListener("submit", (evento) => {
        evento.preventDefault();
        guardarToken("quiosque", $("credencial").value.trim());
        location.reload();
    });

    $("continuar-aqui").addEventListener("click", () => inatividade.armar(esperaPorTela[telaAtual] ?? 0));

    for (const tipo of ["pointerdown", "keydown"]) {
        document.addEventListener(tipo, (evento) => {
            if (evento.target?.id !== "continuar-aqui" && !$("faixa-inatividade").hidden) {
                inatividade.armar(esperaPorTela[telaAtual] ?? 0);
            } else if ($("faixa-inatividade").hidden) {
                inatividade.armar(telaAtual === "tela-cpf" ? ($("cpf").value ? 60 : 0) : esperaPorTela[telaAtual] ?? 0);
            }
        });
    }
}

function mostrar(tela, fala) {
    telaAtual = tela;
    mostrarTela(tela);
    inatividade.armar(esperaPorTela[tela] ?? 0);
    voz.falar(fala);
}

/** Volta ao começo, sem nada do trabalhador anterior na tela. */
function comeco() {
    pararCamera();
    cpf = "";

    for (const campo of [$("cpf"), $("codigo")]) {
        campo.value = "";
        campo.removeAttribute("aria-invalid");
    }

    $("cpf-erro").textContent = "";
    $("codigo-erro").textContent = "";
    $("cpf-mostrado").textContent = "";
    mostrar("tela-cpf");
}

function semAcesso(motivo) {
    if (motivo) {
        $("sem-acesso-motivo").textContent = motivo;
    }

    $("local").textContent = "Quiosque sem credencial";
    mostrar("tela-sem-acesso");
}

function peloCodigo() {
    $("codigo").value = "";
    $("codigo-erro").textContent = "";
    mostrar("tela-codigo", "Digite os seis números do seu código pessoal.");
}

async function peloRosto() {
    mostrar("tela-rosto");
    let ultimaInstrucao = "";
    let ultimoAviso = "";
    $("instrucao").textContent = "Abrindo a câmera…";
    $("aviso").textContent = "";
    $("seta").textContent = "";

    try {
        fluxo = await abrirCamera($("video"));
    } catch (erro) {
        falhou(erro.message);

        return;
    }

    prova = new ProvaDeVida(api, $("video"), (estado) => {
        const instrucao = estado.instrucao ?? "";
        const aviso = estado.aviso ?? "";

        if (instrucao !== ultimaInstrucao) {
            ultimaInstrucao = instrucao;
            $("instrucao").textContent = instrucao;
            voz.falar(instrucao);
        }

        if (aviso !== ultimoAviso) {
            ultimoAviso = aviso;
            $("aviso").textContent = aviso;
        }

        $("seta").textContent = setaDo(estado.movimento);
    });

    let resultado;

    try {
        resultado = await prova.fazer({ finalidade: "Marcacao", cpf });
    } catch (erro) {
        resultado = { erro };
    } finally {
        pararCamera();
    }

    if (resultado.cancelada) {
        return;
    }

    if (resultado.erro) {
        falhou(resultado.erro.message);
    } else if (resultado.estado.situacao === "Concluida") {
        feito(resultado.estado.marcacao);
    } else {
        falhou(resultado.estado.mensagem);
    }
}

async function marcarPeloCodigo(evento) {
    evento.preventDefault();
    const codigo = $("codigo").value;

    if (!/^\d{6}$/.test(codigo)) {
        recusarCampo("codigo", "O código pessoal tem 6 números.");

        return;
    }

    const teclas = document.querySelectorAll("[data-teclado=codigo] button");
    teclas.forEach((tecla) => { tecla.disabled = true; });

    try {
        feito(await api.post("/api/quiosque/marcacoes", { cpf, codigo }));
    } catch (erro) {
        $("codigo").value = "";

        if (erro.status === 422 || erro.status === 429) {
            recusarCampo("codigo", erro.message);
        } else {
            falhou(erro.message);
        }
    } finally {
        teclas.forEach((tecla) => { tecla.disabled = false; });
    }
}

function feito(marcacao) {
    const hora = horaParaLer(marcacao.marcadaEm);
    const resumo = `${marcacao.trabalhador.split(" ")[0]}, o seu ponto foi marcado às ${hora.slice(-5)}.`;
    $("feito-resumo").textContent = resumo;
    $("feito-nome").textContent = marcacao.trabalhador;
    $("feito-hora").textContent = hora;
    $("feito-nsr").textContent = String(marcacao.nsr);
    $("feito-hash").textContent = marcacao.hash;
    mostrar("tela-feito", resumo);
}

function falhou(mensagem) {
    $("erro-mensagem").textContent = mensagem;
    mostrar("tela-erro", mensagem);
}

function recusarCampo(id, mensagem) {
    $(id).setAttribute("aria-invalid", "true");
    $(`${id}-erro`).textContent = mensagem;
    $(id).focus();
    voz.falar(mensagem);
}

function pararCamera() {
    if (fluxo) {
        fecharCamera($("video"), fluxo);
        fluxo = null;
    }

    prova = null;
}

function mostrarRelogio() {
    const agora = new Date();
    const relogio = $("relogio");
    relogio.textContent = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit", timeZone: fuso }).format(agora);
    relogio.dateTime = agora.toISOString();
}

/**
 * Sem uso, a tela avisa que vai voltar ao começo e dá 20 segundos para pedir
 * mais tempo: quem vem depois não vê o CPF nem o comprovante de quem foi
 * antes.
 */
function criarInatividade() {
    let espera = 0;
    let contagem = 0;

    function parar() {
        clearTimeout(espera);
        clearInterval(contagem);
        $("faixa-inatividade").hidden = true;
    }

    function avisar() {
        let falta = segundosDoAviso;
        const texto = () => `Sem uso: esta tela volta ao começo em ${falta} segundos.`;
        $("inatividade-texto").textContent = texto();
        $("faixa-inatividade").hidden = false;
        $("continuar-aqui").focus();
        voz.falar(texto());
        contagem = setInterval(() => {
            falta -= 1;

            if (falta <= 0) {
                parar();
                comeco();
            } else {
                $("inatividade-texto").textContent = texto();
            }
        }, 1000);
    }

    return {
        armar(segundos) {
            parar();

            if (segundos > 0) {
                espera = setTimeout(avisar, segundos * 1000);
            }
        },
    };
}
