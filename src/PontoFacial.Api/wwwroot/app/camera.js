// A câmera e a prova de vida (ADR-0020). O aparelho não decide nada: abre a
// câmera, manda os quadros em tempo real e mostra o que o servidor diz. O
// desafio é sorteado e julgado lá, e os quadros não ficam em lugar nenhum.

const setas = { Esquerda: "←", Direita: "→", Cima: "↑", Baixo: "↓" };

/** A seta do movimento pedido, na imagem espelhada que a pessoa vê: a esquerda dela fica à esquerda da tela. */
export function setaDo(movimento) {
    return setas[movimento] ?? "";
}

/** Abre a câmera da frente no vídeo dado. A recusa vira uma frase que diz o que fazer. */
export async function abrirCamera(video) {
    if (!navigator.mediaDevices?.getUserMedia) {
        throw new Error("Este navegador não dá acesso à câmera. Marque pelo código pessoal.");
    }

    let fluxo;

    try {
        fluxo = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: { facingMode: "user", width: { ideal: 640 }, height: { ideal: 480 }, frameRate: { ideal: 15 } },
        });
    } catch (erro) {
        throw new Error(erro?.name === "NotAllowedError"
            ? "A câmera não foi liberada. Libere a câmera para este site, ou marque pelo código pessoal."
            : "A câmera não abriu. Marque pelo código pessoal.");
    }

    video.muted = true;
    video.playsInline = true;
    video.srcObject = fluxo;
    await video.play();

    return fluxo;
}

export function fecharCamera(video, fluxo) {
    for (const trilha of fluxo?.getTracks() ?? []) {
        trilha.stop();
    }

    video.srcObject = null;
}

/**
 * Uma prova de vida diante da câmera: abre a prova na API, tira os quadros no
 * ritmo que ela pede e os manda em lotes, um pedido por vez. Termina quando a
 * API diz que terminou — concluída ou recusada —, quando a pessoa cancela ou
 * quando a rede falha.
 */
export class ProvaDeVida {
    #api;
    #video;
    #aoMudar;
    #abertura;
    #canvas = document.createElement("canvas");
    #fila = [];
    #enviando = false;
    #ativa = false;
    #intervalo = 0;
    #inicio = 0;
    #terminar = () => {};

    /** O que a API disse por último. */
    estado = null;

    /** A abertura é a rota que abre a prova: a do ponto, ou, em desenvolvimento, a da gravação do ensaio. */
    constructor(api, video, aoMudar, abertura = "/api/provas-de-vida") {
        this.#api = api;
        this.#video = video;
        this.#aoMudar = aoMudar;
        this.#abertura = abertura;
    }

    /** Abre a prova e manda os quadros até ela terminar; devolve o resultado: o estado final, o erro, ou que foi cancelada. */
    async fazer(pedido) {
        this.estado = await this.#api.post(this.#abertura, pedido);
        this.#inicio = performance.now();
        this.#ativa = true;
        this.#aoMudar(this.estado);

        const resultado = new Promise((resolver) => {
            this.#terminar = resolver;
        });
        this.#intervalo = setInterval(() => this.#capturar(), 1000 / this.estado.quadrosPorSegundo);

        return resultado;
    }

    async cancelar() {
        if (!this.#ativa) {
            return;
        }

        this.#parar();

        try {
            await this.#api.apagar(`${this.#abertura}/${this.estado.id}`);
        } catch {
            // A prova vence sozinha no servidor.
        }

        this.#terminar({ cancelada: true });
    }

    #parar() {
        this.#ativa = false;
        clearInterval(this.#intervalo);
    }

    #capturar() {
        const video = this.#video;

        if (!this.#ativa || video.readyState < 2 || !video.videoWidth) {
            return;
        }

        // O tempo é o da câmera, medido aqui; o servidor confere que ele anda junto com o relógio dele.
        const quadro = { em: Math.round(performance.now() - this.#inicio), imagem: null };
        const escala = Math.min(1, this.estado.ladoMaximo / Math.max(video.videoWidth, video.videoHeight));
        this.#canvas.width = Math.round(video.videoWidth * escala);
        this.#canvas.height = Math.round(video.videoHeight * escala);
        this.#canvas.getContext("2d").drawImage(video, 0, 0, this.#canvas.width, this.#canvas.height);
        this.#fila.push(quadro);
        this.#canvas.toBlob((imagem) => {
            quadro.imagem = imagem;
            this.#enviar();
        }, "image/jpeg", 0.8);
    }

    async #enviar() {
        if (this.#enviando || !this.#ativa) {
            return;
        }

        const lote = [];

        while (lote.length < 10 && this.#fila.length && this.#fila[0].imagem) {
            lote.push(this.#fila.shift());
        }

        if (!lote.length) {
            return;
        }

        const formulario = new FormData();

        for (const quadro of lote) {
            formulario.append("quadro", quadro.imagem, `quadro-${quadro.em}.jpg`);
            formulario.append("em", String(quadro.em));
        }

        this.#enviando = true;

        try {
            this.estado = await this.#api.enviar(this.estado.quadros, formulario);
        } catch (erro) {
            this.#parar();
            this.#terminar({ erro });

            return;
        } finally {
            this.#enviando = false;
        }

        if (!this.#ativa) {
            return;
        }

        this.#aoMudar(this.estado);

        if (this.estado.situacao !== "EmAndamento") {
            this.#parar();
            this.#terminar({ estado: this.estado });

            return;
        }

        this.#enviar();
    }
}
