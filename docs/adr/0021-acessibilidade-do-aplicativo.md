# ADR-0021 — O aplicativo segue as WCAG 2.2 até o nível AA, conferidas no navegador, e o código pessoal é a saída de quem não faz a prova

**Status:** aceita

## Contexto

O ponto é obrigatório para todo trabalhador, e não só para quem lida bem com telas. Na portaria de uma obra estão:

- quem lê com dificuldade;
- quem não enxerga bem de perto;
- quem está de luva, com pressa e sol na tela;
- quem não enxerga.

A Lei Brasileira de Inclusão (Lei 13.146/2015, art. 63) pede acessibilidade nos sítios da internet das empresas com sede no país. O aplicativo é uma página web (ADR-0020), e a referência técnica são as WCAG.

A prova de vida pede o que nem todos conseguem: ver a instrução e mexer a cabeça no tempo dela. Isso não pode virar barreira para marcar o ponto.

## Decisão

1. **A meta são as WCAG 2.2 até o nível AA.** Do nível AAA, o aplicativo também cumpre o contraste de 7:1. O axe confere cada tela no Chrome de verdade, nos testes de ponta a ponta:
   - o quiosque em cada passo, com o erro, com a câmera ligada e com o aviso de tela parada;
   - o Meu ponto, com as janelas da câmera e da revogação.

   Uma violação quebra o teste.
2. **Uma coisa por tela, com o foco no título.**
   - Cada passo do quiosque é a página inteira, com o título no nível 1.
   - O foco vai para o título a cada passo, e o leitor de tela diz onde a pessoa está.
   - O quiosque inteiro funciona só com o teclado, e um teste o percorre assim.
   - O foco aparece sempre, com contorno de 4 pixels.
3. **A instrução vai por três caminhos.**
   - O texto, grande.
   - A seta, na imagem espelhada que a pessoa vê.
   - A voz, se alguém a liga: o quiosque fala cada instrução em português e lembra a escolha.

   As mudanças são anunciadas pelas regiões vivas: as instruções com calma, os erros na hora. O vídeo da câmera fica escondido do leitor de tela, porque não diz nada que o texto já não diga.
4. **Alvos grandes e letra grande.**
   - Todo botão tem pelo menos 48 pixels de altura, e as teclas do quiosque, mais.
   - O quiosque tem teclado numérico na tela. O teclado do sistema não cobre a tela, e o físico também funciona.
   - A letra parte de 18 pixels no celular e de 22,5 no quiosque.
   - Nada rola de lado numa tela de 320 pixels.
   - O aplicativo respeita o movimento reduzido, as cores forçadas do sistema e o modo escuro.
5. **O tempo da prova de vida é parte da segurança, e o código pessoal não tem tempo.**
   - Os 6 segundos por movimento são o que separa a pessoa do vídeo gravado (ADR-0007). Estendê-los enfraqueceria a prova, e por isso valem como exceção de tempo essencial (WCAG 2.2.1).
   - Quem não consegue fazer a prova marca pelo código pessoal, sem limite de tempo, e a marcação vale o mesmo (ADR-0002).
   - A tela de recusa sempre oferece o código.
6. **O quiosque volta sozinho ao começo, mas avisa antes.** Uma tela parada volta ao começo, para quem vem depois não ver o CPF nem o comprovante de quem foi antes. Antes de voltar, ela avisa, põe o foco no botão "Continuar aqui" e dá 20 segundos para pedir mais tempo (WCAG 2.2.1).

## Consequências

- Os testes de ponta a ponta pegam o que o axe pega: contraste, nomes, papéis, títulos, regiões. Eles também conferem o foco, o teclado, a largura, os alvos e a voz.
- O axe não substitui gente. O aplicativo não foi testado com leitores de tela de verdade (NVDA, TalkBack, VoiceOver) nem com pessoas com deficiência. Esse teste fica para a Parte 8, com o ensaio de campo da falsa rejeição (ADR-0008).
- A prova de vida não é acessível a quem não enxerga. Para essa pessoa, a voz ajuda, mas não basta: o meio dela é o código pessoal, e é por isso que ele não pode faltar em nenhum coletor.
- O texto do aplicativo é escrito para quem lê pouco, em frases curtas que dizem o que fazer. As mensagens da API já são escritas assim (ADR-0017), e o aplicativo as mostra como vieram.
