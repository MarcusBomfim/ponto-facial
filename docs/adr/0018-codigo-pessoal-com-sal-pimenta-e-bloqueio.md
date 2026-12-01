# ADR-0018 — O código pessoal tem seis dígitos escolhidos pelo trabalhador, fica guardado com sal e pimenta e bloqueia no quinto erro

**Status:** aceita

## Contexto

No celular, o trabalhador marca autenticado com a própria senha, que é o código pessoal do domínio (ADR-0017). No tablet da portaria, a senha não serve. O tablet é de todos, e quem marca não entra na conta dele a cada marcação. Ali, o trabalhador diz quem é pelo CPF e confirma pelo rosto ou por um código curto. Sem esse código, a biometria deixaria de ser opcional no quiosque (ADR-0002).

Um código curto tem três riscos.

- **Ser adivinhado.** Seis dígitos são um milhão de códigos, e os mais comuns, como 123456 e a data de nascimento, são muito menos que isso. O CPF digitado no quiosque fica à vista de quem está atrás na fila.
- **Vazar com o banco.** Um milhão de tentativas é pouco para quem tem a cópia do banco, por mais lento que seja o hash.
- **Mostrar quem tem código.** O quiosque não deve servir para descobrir quais CPFs têm código, nem quais existem.

## Decisão

1. **O trabalhador escolhe o código, e ninguém mais o sabe.** Ele o define no aplicativo, autenticado. O RH pode apagar o código esquecido, mas não define um. Se o RH soubesse o código, poderia marcar pelo trabalhador, e a Portaria proíbe que a empresa marque por ele (art. 74).
2. **O código é recusado quando é fácil de adivinhar.** O domínio (`CodigoPessoal.Novo`) recusa:
   - todos os dígitos iguais;
   - uma sequência, como 123456 ou 654321;
   - um bloco repetido, como 121212 ou 123123;
   - seis dígitos seguidos do próprio CPF.

   Na conferência, o código digitado só precisa ter seis dígitos (`CodigoPessoal.Digitado`). Se a conferência recusasse um código fraco, a recusa diria como o código guardado não é.
3. **O banco guarda o PBKDF2 do código, e não o código.** O cálculo usa SHA-256, 100 mil iterações e um sal de 16 bytes por linha. Antes do PBKDF2, o código é temperado por HMAC com a pimenta: um segredo de 32 bytes que fica fora do banco, como a chave mestra (ADR-0014). O HMAC também leva a empresa e o CPF, e o hash copiado para a linha de outro trabalhador não confere.
4. **No quinto erro seguido, o código fica bloqueado por 15 minutos.** Durante o bloqueio, nem o código certo é aceito. Depois dele, a contagem recomeça, e o acerto também a zera. Quem tenta adivinhar faz 5 tentativas a cada 15 minutos, e levaria anos para ter metade de chance com um código.
5. **Quem não tem código leva a mesma resposta de quem errou, no mesmo tempo.** O PBKDF2 é calculado do mesmo jeito, sobre um sal qualquer.

## Consequências

- Quem copia o banco sem a pimenta não testa código nenhum. Se a pimenta vazar com o banco, as iterações ainda fazem cada CPF custar horas de processador.
- A pimenta é mais um segredo da instalação, ao lado da chave dos tokens, da chave mestra e do certificado. Trocá-la invalida todos os códigos, e cada trabalhador define o dele de novo. Em desenvolvimento, ela é derivada da semente pública, como as outras chaves (ADR-0017).
- O bloqueio diz até quando dura, para o trabalhador saber o que fazer. Essa resposta só existe para quem tem código, e por isso mostra que aquele CPF tem um. É o preço de não deixar o trabalhador sem explicação. Quem provoca o bloqueio precisa errar cinco vezes no tablet da empresa, autenticado como quiosque.
- O bloqueio é por trabalhador. Quem tenta todos os CPFs com o mesmo código não é parado por ele. Um limite de tentativas por quiosque fica para a Parte 8, com a observabilidade.
- O trabalhador sem celular define o código entrando com a própria senha em qualquer navegador, como o do computador do RH.
