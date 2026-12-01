// O teclado numérico da tela do quiosque: teclas grandes, que funcionam ao
// toque, ao mouse e pelo teclado de verdade. O campo continua aceitando o
// teclado físico; o da tela só escreve nele.

/**
 * Monta as teclas no contêiner e as liga ao campo. A tecla de confirmar
 * envia o formulário do campo.
 */
export function montarTeclado(conteiner, campo, rotuloDeConfirmar) {
    conteiner.replaceChildren();
    conteiner.setAttribute("role", "group");
    conteiner.setAttribute("aria-label", "Teclado numérico");

    for (const tecla of ["1", "2", "3", "4", "5", "6", "7", "8", "9", "apagar", "0", "confirmar"]) {
        const botao = document.createElement("button");
        botao.type = "button";
        botao.className = "tecla";

        if (tecla === "apagar") {
            botao.textContent = "⌫";
            botao.setAttribute("aria-label", "Apagar o último número");
            botao.addEventListener("click", () => escrever(campo, campo.value.replace(/\d\D*$/, "")));
        } else if (tecla === "confirmar") {
            botao.textContent = rotuloDeConfirmar;
            botao.classList.add("confirmar");
            botao.addEventListener("click", () => campo.form?.requestSubmit());
        } else {
            botao.textContent = tecla;
            botao.addEventListener("click", () => {
                if (campo.value.replace(/\D/g, "").length < Number(campo.dataset.digitos ?? campo.maxLength)) {
                    escrever(campo, campo.value + tecla);
                }
            });
        }

        conteiner.append(botao);
    }
}

function escrever(campo, valor) {
    campo.value = valor;
    campo.dispatchEvent(new Event("input", { bubbles: true }));
}
