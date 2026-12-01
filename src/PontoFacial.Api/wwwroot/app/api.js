// O que as páginas do aplicativo repetem: a API com o token, os erros dela,
// as telas e os anúncios para o leitor de tela (ADR-0020 e ADR-0021).

/** Um ProblemDetails da API, com a mensagem do domínio, que já é escrita para quem usa. */
export class ErroDaApi extends Error {
    constructor(status, problema) {
        super(problema?.detail ?? `A API respondeu ${status}.`);
        this.status = status;
        this.tipo = problema?.type?.split("#")[1] ?? null;
    }
}

const prefixo = "ponto-facial.token.";

/** O token guardado neste aparelho para o papel; nada, se não há, ou se o navegador não guarda. */
export function lerToken(papel) {
    try {
        return localStorage.getItem(prefixo + papel);
    } catch {
        return null;
    }
}

export function guardarToken(papel, token) {
    try {
        if (token) {
            localStorage.setItem(prefixo + papel, token);
        } else {
            localStorage.removeItem(prefixo + papel);
        }
    } catch {
        // Sem armazenamento, o token vale só enquanto a página estiver aberta.
    }
}

/** As claims do token, só para mostrar: quem confere o token é a API. */
export function lerClaims(token) {
    try {
        const carga = token.split(".")[1].replaceAll("-", "+").replaceAll("_", "/");
        const bytes = Uint8Array.from(atob(carga), (c) => c.charCodeAt(0));

        return JSON.parse(new TextDecoder().decode(bytes));
    } catch {
        return {};
    }
}

/** A API, em nome do token dado; sem token, só as rotas abertas, como as de desenvolvimento. */
export function criarApi(token) {
    async function pedir(metodo, caminho, corpo, formulario) {
        const cabecalhos = { Accept: "application/json, application/problem+json, application/pdf" };

        if (token) {
            cabecalhos.Authorization = `Bearer ${token}`;
        }
        let body;

        if (formulario) {
            body = formulario;
        } else if (corpo !== undefined) {
            cabecalhos["Content-Type"] = "application/json";
            body = JSON.stringify(corpo);
        }

        let resposta;

        try {
            resposta = await fetch(caminho, { method: metodo, headers: cabecalhos, body, cache: "no-store" });
        } catch {
            throw new ErroDaApi(0, { detail: "Sem conexão com o servidor. Confira a rede e tente de novo." });
        }

        const tipo = resposta.headers.get("Content-Type") ?? "";

        if (!resposta.ok) {
            const problema = tipo.includes("json") ? await resposta.json().catch(() => null) : null;

            if (resposta.status === 401) {
                throw new ErroDaApi(401, { detail: "O acesso deste aparelho venceu ou não vale mais. Entre de novo." });
            }

            if (resposta.status === 403 && !problema) {
                throw new ErroDaApi(403, { detail: "Este acesso não permite isso." });
            }

            throw new ErroDaApi(resposta.status, problema);
        }

        if (resposta.status === 204) {
            return null;
        }

        return tipo.includes("json") ? resposta.json() : resposta.blob();
    }

    return {
        get: (caminho) => pedir("GET", caminho),
        post: (caminho, corpo) => pedir("POST", caminho, corpo ?? {}),
        put: (caminho, corpo) => pedir("PUT", caminho, corpo),
        apagar: (caminho) => pedir("DELETE", caminho),
        enviar: (caminho, formulario) => pedir("POST", caminho, undefined, formulario),
    };
}

/** Fala com o leitor de tela pela região de anúncio da página. */
export function anunciar(texto) {
    const regiao = document.getElementById("anuncio");

    if (!regiao) {
        return;
    }

    regiao.textContent = "";
    setTimeout(() => {
        regiao.textContent = texto;
    }, 60);
}

/** Mostra uma tela e esconde as outras; o foco vai para o título dela, e o leitor de tela lê onde a pessoa está. */
export function mostrarTela(id) {
    for (const tela of document.querySelectorAll("[data-tela]")) {
        tela.hidden = tela.id !== id;
    }

    const titulo = document.querySelector(`#${id} h1, #${id} h2`);
    titulo?.focus();
}

/** O CPF com a máscara, à medida que a pessoa digita: só os números contam. */
export function mascararCpf(texto) {
    const d = texto.replace(/\D/g, "").slice(0, 11);

    if (d.length > 9) {
        return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6, 9)}-${d.slice(9)}`;
    }

    if (d.length > 6) {
        return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6)}`;
    }

    if (d.length > 3) {
        return `${d.slice(0, 3)}.${d.slice(3)}`;
    }

    return d;
}

/**
 * Um instante da API, como a autorização ou o código definido, na hora deste
 * aparelho: "23/11/2026 07:00". A API os devolve em UTC.
 */
export function instanteParaLer(texto) {
    const instante = new Date(texto ?? "");

    if (Number.isNaN(instante.getTime())) {
        return texto ?? "";
    }

    return new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" })
        .format(instante)
        .replace(",", "");
}

/**
 * A hora de uma marcação, como o registro a grava na hora do estabelecimento,
 * "2026-11-23T07:58-03:00", para ler: "23/11/2026 07:58". É a do comprovante,
 * e não muda com o fuso do aparelho.
 */
export function horaParaLer(texto) {
    const partes = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(texto ?? "");

    return partes ? `${partes[3]}/${partes[2]}/${partes[1]} ${partes[4]}:${partes[5]}` : (texto ?? "");
}
