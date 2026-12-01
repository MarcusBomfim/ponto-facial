// As instruções faladas, para quem lê com dificuldade ou não enxerga bem a
// tela de longe (ADR-0021). Ficam desligadas até alguém ligar, e o aparelho
// lembra da escolha.

const chave = "ponto-facial.voz";

function lerEscolha() {
    try {
        return localStorage.getItem(chave) === "ligada";
    } catch {
        return false;
    }
}

export const voz = {
    ligada: lerEscolha(),

    get disponivel() {
        return "speechSynthesis" in window;
    },

    alternar() {
        this.ligada = !this.ligada;

        try {
            localStorage.setItem(chave, this.ligada ? "ligada" : "desligada");
        } catch {
            // Sem armazenamento, a escolha vale só nesta página.
        }

        if (!this.ligada && this.disponivel) {
            speechSynthesis.cancel();
        }

        return this.ligada;
    },

    falar(texto) {
        if (!this.ligada || !this.disponivel || !texto) {
            return;
        }

        speechSynthesis.cancel();
        const fala = new SpeechSynthesisUtterance(texto);
        fala.lang = "pt-BR";
        fala.rate = 0.95;
        speechSynthesis.speak(fala);
    },
};
