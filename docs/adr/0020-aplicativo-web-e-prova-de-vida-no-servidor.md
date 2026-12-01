# ADR-0020 — O aplicativo é uma página web sem build, a prova de vida roda no servidor, e o quiosque é um papel do token

**Status:** aceita

## Contexto

A Parte 7 leva o ponto à câmera, em dois aparelhos.

- **O celular do trabalhador.** É dele, e ele entra com a própria senha.
- **O tablet da portaria, em modo quiosque.** É de todos. O trabalhador diz quem é pelo CPF e confirma pelo rosto ou pelo código pessoal (ADR-0018).

O desenho tem de responder a três perguntas.

- **Onde a prova de vida é decidida.** No aparelho, o resultado vem de quem quer marcar. Um "aprovado" mandado pela rede vale o que vale a palavra de quem o mandou.
- **Que aplicativo.** O tablet barato da portaria e o celular de quem trabalha na obra têm de abrir sem loja, sem instalação demorada e sem pacote grande.
- **Quem é o quiosque.** Ele não é uma pessoa e não tem CPF. Mesmo assim, marca pelos outros.

## Decisão

1. **A prova de vida roda no servidor.**
   - O servidor sorteia o desafio e julga cada quadro, com o rosto da Parte 2 e o acompanhamento da Parte 3.
   - O aparelho abre a câmera e manda 10 quadros por segundo, em JPEG de até 640 pixels, em lotes de um pedido por vez. Ele mostra a instrução que a resposta traz.
   - Cada quadro custa uns 11 ms de processador; um núcleo dá conta de umas nove provas ao mesmo tempo.
   - Os quadros não são guardados em lugar nenhum. A prova vive na memória, dura no máximo 90 segundos, vence depois de 15 sem quadro e serve uma vez só. Acima de 64 provas ao mesmo tempo, a API pede para tentar de novo em 5 segundos.
2. **O tempo de cada quadro é o da câmera, preso ao relógio do servidor.**
   - O aparelho diz quantos milissegundos se passaram desde a abertura da prova. O instante do quadro é a abertura, no relógio do servidor, mais esse tempo. O acompanhamento do rosto precisa dos intervalos da câmera, e não dos da rede, que chegam em rajadas.
   - O quadro não pode estar mais de 1 segundo no futuro do servidor, nem chegar mais de 3 segundos depois de tirado.
   - Quem prepara uma prova com calma, longe da câmera, quadro a quadro, não chega a tempo.
3. **Aprovada, a prova marca ou cadastra no mesmo pedido.** Na marcação, o rosto é conferido com o cadastro. A marcação entra na fila com a hora do servidor (ADR-0019). No cadastro, duas provas viram o modelo do rosto.
4. **No quiosque, a falha de identificação tem uma mensagem só.** Sem autorização, sem cadastro ou com um rosto que não confere, a resposta é a mesma, e o motivo vai para o log sem o CPF. No celular, o trabalhador vê o que falta, porque os dados são dele.
5. **O quiosque é um papel do token.**
   - O token traz a empresa, o estabelecimento e o aparelho (`sub`), e nenhum CPF. Quem o emite é o provedor de identidade, como os outros tokens (ADR-0017).
   - O quiosque marca no estabelecimento dele, como dispositivo eletrônico, e não lê o ponto de ninguém.
   - Dois tablets na mesma obra fazem provas ao mesmo tempo, cada um a sua, porque o aparelho está no token.
6. **O aplicativo é uma página web instalável, servida pela própria API.**
   - É HTML, CSS e JavaScript em módulos, sem framework e sem build, na pasta `wwwroot`. O que decide está no servidor, em C#, e o que roda no aparelho é a tela e a câmera.
   - O manifesto deixa instalar no celular e no tablet. No tablet, o modo quiosque é o do próprio sistema: a fixação de tela do Android e o Acesso Guiado do iPad.
   - A política de conteúdo só deixa rodar os scripts da própria origem, sem nada escrito dentro do HTML. A câmera só abre para esta origem, e o que a API devolve não vai para cache.
7. **Em desenvolvimento, a API monta a obra de exemplo.** A rota `/desenvolvimento/obra-de-exemplo` cria uma construtora com a obra, o João e a Maria, e devolve os tokens que um provedor de identidade daria. Fora do ambiente Development, a rota não existe.

## Consequências

- O que o aparelho manda são imagens, e a decisão é do servidor. O ataque que sobra é injetar um vídeo no lugar da câmera, respondendo ao desafio em tempo real. Ele já estava fora do ensaio da Parte 3 (ADR-0008). A base de tempo o obriga a ser feito ao vivo, e não com calma.
- A prova de vida precisa de rede. Sem rede, o celular não marca pelo rosto. A marcação off-line, que o domínio aceita (anexo IX, itens 4 e 5), ainda não tem aplicativo.
- A prova fica na memória da instância que a abriu. Com mais de uma instância da API, os pedidos de uma prova têm de voltar à mesma, com afinidade de sessão no balanceador. Isso entra na Parte 8, com o Docker.
- O tempo da prova de vida é parte da segurança, e não dá para estender. O código pessoal não tem limite de tempo, e é a alternativa de quem não consegue fazer a prova (ADR-0021).
- O login do celular pelo provedor de identidade, com OIDC e PKCE, entra na Parte 8, com a troca para RS256. Até lá, o aplicativo aceita o token colado e, em desenvolvimento, o da obra de exemplo.
