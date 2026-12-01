// A página inicial: os dois aplicativos e, só em desenvolvimento, a obra de
// exemplo com os acessos que um provedor de identidade daria.

import { guardarToken } from "./api.js";

const $ = (id) => document.getElementById(id);
let tokens = null;

iniciar();

async function iniciar() {
    try {
        const resposta = await fetch("/desenvolvimento", { cache: "no-store" });
        $("desenvolvimento").hidden = !resposta.ok;
    } catch {
        // Sem a rota, não é desenvolvimento.
    }

    $("montar-obra").addEventListener("click", montar);

    for (const botao of document.querySelectorAll("[data-entrar]")) {
        botao.addEventListener("click", () => {
            guardarToken("trabalhador", tokens[botao.dataset.entrar]);
            location.assign("/meu-ponto/");
        });
    }
}

async function montar() {
    $("montar-obra").disabled = true;
    $("obra-erro").textContent = "";

    try {
        const resposta = await fetch("/desenvolvimento/obra-de-exemplo", { method: "POST", cache: "no-store" });

        if (!resposta.ok) {
            throw new Error((await resposta.json().catch(() => null))?.detail ?? `A API respondeu ${resposta.status}.`);
        }

        const obra = await resposta.json();
        tokens = obra.tokens;
        guardarToken("quiosque", tokens.quiosque);
        $("obra-resultado").textContent = `Obra montada. O quiosque deste navegador já é o da obra. O código pessoal do João no quiosque é ${obra.codigoDoJoao}; a Maria define o dela no Meu ponto.`;
        $("obra-montada").hidden = false;
    } catch (erro) {
        $("obra-erro").textContent = erro.message;
    } finally {
        $("montar-obra").disabled = false;
    }
}
