# ADR-0022 — A falsa rejeição se mede com provas gravadas pelo próprio aplicativo, só em desenvolvimento e fora do repositório

**Status:** aceita

## Contexto

A falsa rejeição da prova de vida nunca foi medida (ADR-0008). O critério de relevo saiu só dos ataques, numa câmera simulada. Nenhum teste aprova um rosto de verdade na prova de vida de verdade.

Um primeiro teste com vídeos de celular, feitos com outro aplicativo, deu dois sinais:

- **O reconhecimento passou** com a luz de frente e com contraluz, com e sem óculos.
- **O acompanhamento do rosto se perdeu** no começo da primeira virada, em todos os vídeos. O rosto virou rápido e quase de perfil.

Os vídeos não eram o que o servidor recebe. Eles tinham sido recomprimidos, estavam a 30 quadros por segundo e não seguiam um desafio da tela. Para medir de verdade, a sessão tem de ser o que o servidor recebe: os quadros em JPEG, no ritmo do aplicativo, com a pessoa seguindo a instrução.

## Decisão

1. **A gravação é uma página do próprio aplicativo**, em `/gravar/`, com a câmera, a instrução e a seta do quiosque. Ela usa as rotas `/desenvolvimento/gravacoes`, que só existem no ambiente Development.
2. **A prova é a de verdade:** o mesmo detector, o mesmo acompanhamento, o mesmo critério e a mesma base de tempo da API. Ela não identifica ninguém: não há trabalhador, cadastro nem marcação.
3. **Cada prova vai para uma pasta**, dentro da pasta dita a cada subida da API (`Desenvolvimento:PastaDasGravacoes`). A pasta recebe:
   - os quadros como o servidor os recebeu;
   - o `tempos.txt`, com o tempo de cada quadro em milissegundos;
   - o `sessao.txt`, com o desafio, a taxa de quadros, a condição anotada (a luz, os óculos, a câmera), o resultado e o motivo.

   A prova cancelada, ou trocada por outra, sai da pasta, porque não é uma recusa da prova de vida. A recusa do servidor, como os quadros atrasados, fica, com o motivo.
4. **A pasta das gravações fica fora do repositório.** Sem ela configurada, a gravação está desligada. Uma pasta dentro do repositório é recusada: os quadros do rosto não podem ir para o Git.
5. **A ferramenta de ensaio refaz cada prova** com os tempos gravados (`--so-genuinas`) e escreve o relatório da falsa rejeição: o BPCER, com o intervalo de 95%, a recusa por condição e o motivo de cada uma. Só o relatório vai para o repositório.

## Consequências

- **É a única exceção** a "os quadros não ficam em lugar nenhum" (ADR-0020), e ela é estreita:
  - só existe em desenvolvimento;
  - só grava com a pasta configurada;
  - quem grava é a própria pessoa, no próprio computador.
- **A medida vale para quem gravou.** A taxa de uma empresa pede o pessoal dela, com um termo próprio para a gravação, e isso fica para a Parte 8.
- **As mesmas sessões servem de banco de provas.** A ferramenta refaz cada sessão do mesmo jeito. Uma mudança no acompanhamento ou no critério pode ser medida contra elas antes de entrar: a recusa de gente de verdade e o APCER do ensaio de ataques, juntos.
