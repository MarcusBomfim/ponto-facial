# ADR-0023 — Quando o acompanhamento se perde ou a câmera trava, a prova de vida retoma com o mesmo rosto, no máximo duas vezes

**Status:** aceita

## Contexto

Pela ADR-0007, a prova de vida recusava na hora em dois casos: quando o acompanhamento do rosto se perdia e quando a câmera deixava passar mais de 0,25 s entre dois quadros. Os dois casos aparecem com gente de verdade, e nenhum deles é um ataque:

- **O rosto vira longe demais.** Nos vídeos de celular da ADR-0022, o acompanhamento se perdeu no começo da primeira virada, em todos eles. O rosto foi quase até o perfil.
- **O aparelho é lento.** Um celular fraco, ou um navegador ocupado, segura o quadro por mais de 0,25 s. No CI, a análise de acessibilidade travou a página no meio da prova, e a prova recusou por "câmera falhando".

Um experimento na câmera simulada do ensaio separou a velocidade do ângulo. As fotos da NASA, curvadas como um rosto, giraram de 2° em 2° a partir da frente, sem quadros no meio:

| Superfície | Onde o acompanhamento se perdeu (15 tentativas) |
|---|---|
| curvada, girando para o lado | entre 30° e 38° em 4 delas; entre 64° e 70° em 9; nunca em 2 |
| curvada, inclinando para cima | em 42° em 3; entre 56° e 70° em 8; nunca em 4 |
| plana, girando para o lado | nunca, até 70° |

A foto plana aguentou até um giro de 240° por segundo. Com 3, 4 ou 5 níveis na pirâmide do fluxo óptico, o resultado foi o mesmo. **O que perde o acompanhamento é o rosto quase de perfil, e não a pressa**: o olho do lado de lá some atrás do nariz, e o ponto dele não volta ao lugar na conferência de volta. Mais níveis na pirâmide não ajudam, e eles ficaram como estavam.

Recusar na hora pune quem exagerou no movimento, quem tem um aparelho lento, e quem só piscou longe da câmera. Mas também não dá para seguir em frente como se nada tivesse acontecido. Depois de uma perda, o acompanhamento não garante mais que o rosto é o mesmo. Num buraco de um terço de segundo cabe trocar a foto.

## Decisão

1. **A perda vira uma retomada.** Quando o acompanhamento se perde, ou passa mais de 0,25 s entre dois quadros, a prova não recusa. O movimento em curso é descartado, e a tela pede "Volte para a frente", com um aviso:
   - "O rosto virou rápido ou longe demais. Volte para a frente, e a prova continua.";
   - ou, no buraco entre quadros, "A câmera travou por um instante. Volte para a frente, e a prova continua."
2. **A retomada só aceita o mesmo rosto.** Cada quadro volta a ser uma tentativa de captura, como antes de a prova começar: um rosto só, perto, inteiro e de frente. O vetor dele é comparado com o do começo da prova pelo limiar calibrado do reconhecimento (ADR-0006). Se for a mesma pessoa, esse quadro é a referência nova, e o movimento recomeça do zero, com o tempo inteiro. Se for outro rosto, a prova recusa por rosto perdido.
3. **São no máximo 2 retomadas por prova.** A terceira perda recusa, pelo motivo dela.
4. **A retomada espera 5 s.** Sem o rosto de frente nesse tempo, a prova recusa pelo motivo que causou a retomada.
5. **A tela previne o exagero.** No auge, a instrução passa a "Segure assim, sem virar mais.". Quando o rosto passa de uns 35° no sentido pedido, o aviso diz "Não precisa virar tanto.". Na cabeça dos testes, o mínimo que conta é de uns 15° para o lado e de uns 10° para cima ou para baixo.
6. **A prova diz quantas vezes retomou.** O número vai no resultado, no `sessao.txt` da gravação (ADR-0022) e no relatório da falsa rejeição.

## Consequências

- **A troca de rosto continua não passando**, e por dois caminhos. Uma foto do trabalhador mostrada só no começo e no fim, com um cúmplice fazendo os movimentos, não atravessa:
  - a troca da foto pelo cúmplice perde o acompanhamento, e a retomada pede o rosto de frente do começo;
  - se a foto volta para a retomada, os movimentos seguintes são medidos a partir dela, e uma foto não tem relevo.
  
  Quem passa pela retomada é sempre o rosto que o vetor confere. A identificação ainda confere os vetores do começo e do fim com o cadastro (ADR-0009).
- **Um atacante ganha até duas tentativas a mais dentro da mesma prova.** Ele já podia começar outra prova, então a retomada não abre um caminho novo, mas o APCER por prova podia subir. O ensaio de ataques foi refeito com a retomada (ADR-0008), com as mesmas 300 tentativas por espécie:
  - mais fotos chegaram ao fim dos movimentos, como a curvada de lado (de 21 para 33) e a dobrada na linha do nariz (de 26 para 37);
  - nenhuma a mais passou no relevo: a pior espécie segue a foto curvada na diagonal, com 3 aceitas em 300;
  - o critério calibrado continua **0,157**;
  - a troca de fotos retomou nas 300 tentativas, e todas terminaram em rosto perdido.
- **A prova pode durar mais.** No pior caso, cada retomada soma até 5 s de espera e 6 s para refazer o movimento.
- **A falsa rejeição medida pelas gravações conta as retomadas.** Uma sessão aceita depois de retomar seria recusada antes desta decisão. O relatório mostra quantas foram assim.
