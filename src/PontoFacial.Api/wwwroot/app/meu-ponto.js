// O Meu ponto, no celular do trabalhador (ADR-0020 e ADR-0021): marcar,
// baixar os comprovantes das últimas 48 horas, definir o código pessoal do
// quiosque e cuidar da biometria — autorizar lendo o termo, cadastrar o rosto
// em duas provas de vida e revogar quando quiser.

import { anunciar, criarApi, guardarToken, horaParaLer, instanteParaLer, lerClaims, lerToken, mostrarTela } from "./api.js";
import { abrirCamera, fecharCamera, ProvaDeVida, setaDo } from "./camera.js";

const $ = (id) => document.getElementById(id);

/** O aplicativo instalado é o aplicativo móvel do Arquivo Fonte de Dados; aberto no navegador, é o navegador. */
const coletor = matchMedia("(display-mode: standalone)").matches ? "AplicativoMovel" : "Navegador";

let api = null;
let termo = null;
let provaAtual = null;
let temRosto = false;

iniciar();

async function iniciar() {
    ligarEventos();
    const token = lerToken("trabalhador");

    if (!token) {
        semAcesso();

        return;
    }

    api = criarApi(token);
    const cpf = lerClaims(token).cpf;

    if (!cpf) {
        semAcesso("O seu acesso venceu ou não vale. Entre de novo.");

        return;
    }

    try {
        const [eu, lugares] = await Promise.all([
            api.get(`/api/trabalhadores/${cpf}`),
            api.get("/api/meus-estabelecimentos"),
        ]);
        $("quem").textContent = eu.nome;
        preencherLugares(lugares);
    } catch (erro) {
        semAcesso(erro.status === 401 || erro.status === 403 ? "O seu acesso venceu ou não vale. Entre de novo." : erro.message);

        return;
    }

    $("sair").hidden = false;
    mostrarTela("tela-ponto");
    await Promise.all([atualizarComprovantes(), atualizarCodigo(), atualizarBiometria()]);
}

function ligarEventos() {
    $("form-token").addEventListener("submit", (evento) => {
        evento.preventDefault();
        guardarToken("trabalhador", $("token").value.trim());
        location.reload();
    });

    $("sair").addEventListener("click", () => {
        guardarToken("trabalhador", null);
        location.reload();
    });

    $("estabelecimento").addEventListener("change", atualizarComprovantes);
    $("marcar-agora").addEventListener("click", marcarAgora);
    $("marcar-rosto").addEventListener("click", marcarPeloRosto);
    $("form-codigo").addEventListener("submit", definirCodigo);
    $("autorizar").addEventListener("click", autorizar);
    $("cadastrar-rosto").addEventListener("click", cadastrarRosto);
    $("revogar").addEventListener("click", () => $("dialogo-revogar").showModal());
    $("dialogo-revogar").addEventListener("close", () => {
        if ($("dialogo-revogar").returnValue === "sim") {
            revogar();
        } else {
            $("revogar").focus();
        }
    });
    $("cancelar-camera").addEventListener("click", () => provaAtual?.cancelar());
    $("dialogo-camera").addEventListener("cancel", () => provaAtual?.cancelar());
}

function semAcesso(motivo) {
    if (motivo) {
        $("sem-acesso-motivo").textContent = motivo;
    }

    mostrarTela("tela-sem-acesso");
}

function preencherLugares(lugares) {
    const lista = $("estabelecimento");
    lista.replaceChildren(...lugares.map((lugar) => new Option(lugar.local, lugar.id)));
    const semLugar = lugares.length === 0;
    $("marcar-agora").disabled = semLugar;
    $("marcar-rosto").disabled = semLugar;

    if (semLugar) {
        $("marcar-erro").textContent = "Você não está incluído no registro de ponto de nenhum estabelecimento. Fale com o RH.";
    }
}

function mensagem(idDoSucesso, idDoErro, texto, erro) {
    $(idDoSucesso).textContent = erro ? "" : texto;
    $(idDoErro).textContent = erro ? texto : "";
}

// ---- Marcar ----------------------------------------------------------------

async function marcarAgora() {
    const botao = $("marcar-agora");
    botao.disabled = true;

    try {
        const marcacao = await api.post(`/api/estabelecimentos/${$("estabelecimento").value}/marcacoes`, { coletor });
        marcado(marcacao);
    } catch (erro) {
        mensagem("marcado", "marcar-erro", erro.message, true);
    } finally {
        botao.disabled = false;
    }
}

async function marcarPeloRosto() {
    const resultado = await provaNoDialogo({ finalidade: "Marcacao", estabelecimento: $("estabelecimento").value, coletor });

    if (resultado.cancelada) {
        $("marcar-rosto").focus();
    } else if (resultado.erro) {
        mensagem("marcado", "marcar-erro", resultado.erro.message, true);
    } else if (resultado.estado.situacao === "Concluida") {
        marcado(resultado.estado.marcacao);
    } else {
        mensagem("marcado", "marcar-erro", resultado.estado.mensagem, true);
    }
}

function marcado(marcacao) {
    const hora = horaParaLer(marcacao.marcadaEm);
    mensagem("marcado", "marcar-erro", `Ponto marcado às ${hora.slice(-5)} de ${hora.slice(0, 10)}, NSR ${marcacao.nsr}. O comprovante está na lista abaixo.`);
    atualizarComprovantes();
}

// ---- Comprovantes -----------------------------------------------------------

async function atualizarComprovantes() {
    const lugar = $("estabelecimento").value;
    const lista = $("comprovantes");

    if (!lugar) {
        lista.replaceChildren();
        $("sem-comprovantes").hidden = false;

        return;
    }

    try {
        const marcacoes = await api.get(`/api/estabelecimentos/${lugar}/comprovantes`);
        lista.replaceChildren(...marcacoes.slice().reverse().map(itemDoComprovante));
        $("sem-comprovantes").hidden = marcacoes.length > 0;
    } catch (erro) {
        lista.replaceChildren();
        $("sem-comprovantes").hidden = false;
        $("sem-comprovantes").textContent = erro.message;
    }
}

function itemDoComprovante(marcacao) {
    const item = document.createElement("li");
    const texto = document.createElement("span");
    const hora = horaParaLer(marcacao.marcadaEm);
    texto.textContent = `${hora} — NSR ${marcacao.nsr}`;

    const botao = document.createElement("button");
    botao.type = "button";
    botao.className = "secundario";
    botao.textContent = "Baixar o PDF";
    botao.setAttribute("aria-label", `Baixar o comprovante de ${hora}, NSR ${marcacao.nsr}`);
    botao.addEventListener("click", async () => {
        try {
            const pdf = await api.get(marcacao.comprovante);
            const endereco = URL.createObjectURL(pdf);
            const link = document.createElement("a");
            link.href = endereco;
            link.download = `comprovante-${String(marcacao.nsr).padStart(9, "0")}.pdf`;
            link.click();
            setTimeout(() => URL.revokeObjectURL(endereco), 10_000);
            anunciar("O comprovante foi baixado.");
        } catch (erro) {
            anunciar(erro.message);
        }
    });

    item.append(texto, botao);

    return item;
}

// ---- Código pessoal ---------------------------------------------------------

async function atualizarCodigo() {
    try {
        const codigo = await api.get("/api/codigo-pessoal");

        if (!codigo.definido) {
            $("codigo-situacao").textContent = "Você ainda não definiu o código. Sem ele, no quiosque, só o rosto identifica você.";

            return;
        }

        const bloqueio = codigo.bloqueadoAte ? ` Ele está bloqueado por erros seguidos até ${instanteParaLer(codigo.bloqueadoAte).slice(-5)}.` : "";
        $("codigo-situacao").textContent = `O seu código foi definido em ${instanteParaLer(codigo.definidoEm)}.${bloqueio} Você pode trocá-lo quando quiser.`;
    } catch (erro) {
        $("codigo-situacao").textContent = erro.message;
    }
}

async function definirCodigo(evento) {
    evento.preventDefault();
    const codigo = $("codigo-novo").value;

    if (!/^\d{6}$/.test(codigo)) {
        mensagem("codigo-resultado", "codigo-erro", "O código tem 6 números.", true);
        $("codigo-novo").focus();

        return;
    }

    if (codigo !== $("codigo-confirmacao").value) {
        mensagem("codigo-resultado", "codigo-erro", "Os dois códigos não são iguais. Digite de novo.", true);
        $("codigo-confirmacao").focus();

        return;
    }

    try {
        await api.put("/api/codigo-pessoal", { codigo });
        $("form-codigo").reset();
        mensagem("codigo-resultado", "codigo-erro", "Código guardado. Use-o no quiosque, com o seu CPF.");
        atualizarCodigo();
    } catch (erro) {
        mensagem("codigo-resultado", "codigo-erro", erro.message, true);
        $("codigo-novo").focus();
    }
}

// ---- Biometria --------------------------------------------------------------

async function atualizarBiometria() {
    let autorizacao = null;
    let cadastro = null;

    try {
        ({ autorizacao, cadastro } = await api.get("/api/biometria"));
    } catch (erro) {
        mensagem("biometria-resultado", "biometria-erro", erro.message, true);
    }

    if (!termo) {
        termo = await api.get("/api/biometria/termo").catch(() => null);
        $("termo-texto").textContent = termo?.texto ?? "";
        $("termo-versao").textContent = termo?.versao ?? "";
        $("termo-finalidade").textContent = termo?.finalidade ?? "";
    }

    const situacao = !autorizacao
        ? "Você não autorizou a biometria. Para marcar pelo rosto, leia o termo e autorize."
        : cadastro
            ? `O seu rosto está cadastrado desde ${instanteParaLer(cadastro.cadastradoEm)}.`
            : `Você autorizou a biometria em ${instanteParaLer(autorizacao.concedidaEm)}, mas ainda não cadastrou o rosto.`;

    temRosto = Boolean(cadastro);
    $("biometria-situacao").textContent = situacao;
    $("autorizar").hidden = Boolean(autorizacao);
    $("cadastrar-rosto").hidden = !autorizacao;
    $("cadastrar-rosto").textContent = cadastro ? "Cadastrar o rosto de novo" : "Cadastrar o rosto";
    $("revogar").hidden = !autorizacao;
    $("marcar-rosto").hidden = !(autorizacao && cadastro);
}

async function autorizar() {
    if (!$("termo").open) {
        $("termo").open = true;
        mensagem("biometria-resultado", "biometria-erro", "Leia o termo abaixo e aperte de novo para autorizar.");
        $("termo").querySelector("summary").focus();

        return;
    }

    try {
        await api.post("/api/biometria/autorizacao", { hashDoTermo: termo.hash });
        mensagem("biometria-resultado", "biometria-erro", "Biometria autorizada. Agora cadastre o rosto.");
        await atualizarBiometria();
        $("cadastrar-rosto").focus();
    } catch (erro) {
        mensagem("biometria-resultado", "biometria-erro", erro.message, true);
        termo = null;
        await atualizarBiometria();
    }
}

async function cadastrarRosto() {
    const resultado = await provaNoDialogo({ finalidade: "Cadastro" });

    if (resultado.cancelada) {
        $("cadastrar-rosto").focus();

        return;
    }

    const texto = resultado.erro?.message ?? (resultado.estado.situacao === "Concluida"
        ? "Rosto cadastrado. Agora você pode marcar pelo rosto, aqui e no quiosque."
        : resultado.estado.mensagem);

    mensagem("biometria-resultado", "biometria-erro", texto, resultado.erro || resultado.estado.situacao !== "Concluida");
    await atualizarBiometria();
}

async function revogar() {
    try {
        await api.apagar("/api/biometria/autorizacao");
        mensagem("biometria-resultado", "biometria-erro", temRosto
            ? "Biometria revogada, e o modelo do seu rosto foi apagado. Marque pelo código pessoal."
            : "Biometria revogada. Marque pelo código pessoal.");
    } catch (erro) {
        mensagem("biometria-resultado", "biometria-erro", erro.message, true);
    }

    await atualizarBiometria();
    $("titulo-biometria").focus();
}

// ---- Câmera -----------------------------------------------------------------

/** A prova de vida numa janela por cima da página: o foco fica nela até terminar. */
async function provaNoDialogo(pedido) {
    const dialogo = $("dialogo-camera");
    const video = $("video");
    let ultimaInstrucao = "";
    let ultimoAviso = "";
    $("instrucao").textContent = "Abrindo a câmera…";
    $("aviso").textContent = "";
    $("seta").textContent = "";
    $("camera-progresso").textContent = "";
    dialogo.showModal();

    let fluxo;

    try {
        fluxo = await abrirCamera(video);
    } catch (erro) {
        dialogo.close();

        return { erro };
    }

    provaAtual = new ProvaDeVida(api, video, (estado) => {
        if (estado.instrucao && estado.instrucao !== ultimaInstrucao) {
            ultimaInstrucao = estado.instrucao;
            $("instrucao").textContent = estado.instrucao;
        }

        if ((estado.aviso ?? "") !== ultimoAviso) {
            ultimoAviso = estado.aviso ?? "";
            $("aviso").textContent = ultimoAviso;
        }

        $("seta").textContent = setaDo(estado.movimento);
        $("camera-progresso").textContent = estado.provas > 1 ? `Prova ${estado.prova} de ${estado.provas}` : "";
    });

    try {
        return await provaAtual.fazer(pedido);
    } catch (erro) {
        return { erro };
    } finally {
        provaAtual = null;
        fecharCamera(video, fluxo);

        if (dialogo.open) {
            dialogo.close();
        }
    }
}
