// Só em desenvolvimento: grava provas de vida de gente de verdade, pela rota
// do ensaio, para medir a falsa rejeição (ADR-0022). A câmera, a instrução e
// a seta são as do quiosque; a prova é a de verdade, no servidor.

import { criarApi } from "./api.js";
import { abrirCamera, fecharCamera, ProvaDeVida, setaDo } from "./camera.js";

const $ = (id) => document.getElementById(id);
const api = criarApi(null);
const rota = "/desenvolvimento/gravacoes";
const movimentos = { Esquerda: "esquerda", Direita: "direita", Cima: "cima", Baixo: "baixo" };

let prova = null;

iniciar();

async function iniciar() {
    $("form-gravar").addEventListener("submit", gravar);
    $("cancelar").addEventListener("click", () => prova?.cancelar());

    try {
        await atualizarSituacao();
        $("gravacao").hidden = false;
    } catch (erro) {
        // A rota sem a pasta diz como ligar; a rota que nem existe é a API fora de Development.
        $("desligada-motivo").textContent = erro.status === 404 && erro.tipo !== "nao-encontrado"
            ? "Esta página só funciona com a API no ambiente Development."
            : erro.message;
        $("desligada").hidden = false;
    }
}

async function atualizarSituacao() {
    const situacao = await api.get(rota);
    const gravadas = situacao.gravadas === 1 ? "1 prova gravada" : `${situacao.gravadas} provas gravadas`;
    const aprovadas = situacao.aprovadas === 1 ? "1 aprovada" : `${situacao.aprovadas} aprovadas`;
    $("situacao").textContent = `${gravadas} em ${situacao.pasta}; ${aprovadas}.`;
}

async function gravar(evento) {
    evento.preventDefault();
    $("erro").textContent = "";
    $("ultima").textContent = "";
    $("gravar").disabled = true;
    $("camera-area").hidden = false;
    $("instrucao").textContent = "Abrindo a câmera…";
    $("aviso").textContent = "";
    $("seta").textContent = "";

    let fluxo;

    try {
        fluxo = await abrirCamera($("video"));
    } catch (erro) {
        terminar(null, erro.message);

        return;
    }

    let ultimaInstrucao = "";
    prova = new ProvaDeVida(api, $("video"), (estado) => {
        if ((estado.instrucao ?? "") !== ultimaInstrucao) {
            ultimaInstrucao = estado.instrucao ?? "";
            $("instrucao").textContent = ultimaInstrucao;
        }

        $("aviso").textContent = estado.aviso ?? "";
        $("seta").textContent = setaDo(estado.movimento);
    }, rota);

    let resultado;

    try {
        resultado = await prova.fazer({ condicao: $("condicao").value.trim() });
    } catch (erro) {
        resultado = { erro };
    } finally {
        fecharCamera($("video"), fluxo);
        prova = null;
    }

    if (resultado.cancelada) {
        terminar(null, null);
        $("ultima").textContent = "Prova cancelada e descartada.";
    } else if (resultado.erro) {
        terminar(null, resultado.erro.message);
    } else {
        terminar(resultado.estado, null);
    }
}

function terminar(estado, erro) {
    $("camera-area").hidden = true;
    $("gravar").disabled = false;
    $("gravar").focus();

    if (erro) {
        $("erro").textContent = erro;

        return;
    }

    if (!estado) {
        return;
    }

    const r = estado.resultado;
    const relevo = (valor) => (valor ?? 0).toLocaleString("pt-BR", { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    const porMovimento = (r?.movimentos ?? []).map((m) => `${movimentos[m.movimento]} ${relevo(m.relevo)}`).join(", ");
    const texto = r?.aprovada
        ? `Aprovada, menor relevo ${relevo(r.menorRelevo)}${porMovimento ? ` (${porMovimento})` : ""}.`
        : `Recusada: ${estado.mensagem ?? r?.motivo ?? "sem motivo"}${porMovimento ? ` Relevo dos movimentos feitos: ${porMovimento}.` : ""}`;

    $("ultima").textContent = texto;
    const item = document.createElement("li");
    item.textContent = `${$("condicao").value.trim() || "sem condição"}: ${texto}`;
    $("resultados").prepend(item);
    $("sem-resultados").hidden = true;
    atualizarSituacao().catch(() => {});
}
