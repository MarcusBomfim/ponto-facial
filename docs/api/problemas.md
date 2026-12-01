# Os problemas da API

Quando um pedido não dá certo, a API responde com um ProblemDetails (RFC 9457), em `application/problem+json`. O campo `type` aponta para uma das seções abaixo, e o `detail` traz a mensagem do domínio, escrita para quem usa o sistema: o aplicativo a mostra como veio.

## regra-do-ponto

**422.** Uma regra do ponto, da jornada ou da biometria recusou o pedido. Exemplos:

- marcação de quem não está incluído no registro;
- inclusão de marcação que ainda não aconteceu;
- horário de mais de 10 horas no dia;
- CPF que não confere;
- termo de consentimento que mudou desde que o trabalhador o leu.

Nada foi gravado.

## nao-encontrado

**404.** O que o pedido aponta não está no banco, ou é de outra empresa, o que dá no mesmo. Exemplos:

- o estabelecimento de outra empresa;
- o registro que ainda não foi aberto;
- o trabalhador que não foi cadastrado;
- a marcação de um NSR que não existe.

## ja-existe

**409.** O que o pedido cria já existe. Exemplos:

- o registro do estabelecimento já aberto;
- a segunda autorização biométrica vigente do mesmo trabalhador;
- o feriado local já cadastrado.

## so-o-proprio

**403.** O trabalhador pediu o que é de outro trabalhador: o espelho, o cadastro, o comprovante. O trabalhador só vê o que é dele. O RH e o gestor veem o de todos.

## pedido-invalido

**400.** O corpo do pedido não está no formato da API. Exemplos:

- JSON malformado;
- um campo que o contrato não tem, como a hora da marcação, que é sempre a do servidor;
- um campo obrigatório que falta;
- um valor que não é dos aceitos.

## conteudo-adulterado

**500.** O que está no banco não é o que o sistema gravou:

- a marcação que não confere com o hash dela;
- a numeração com buraco;
- o modelo do rosto que não decifra.

A API recusa o pedido em vez de devolver o dado, e o registro do log tem o nível crítico. É caso de auditoria, e não de repetir o pedido.

## nao-identificado

**422.** O quiosque não identificou o trabalhador pelo CPF e pelo código pessoal. A mensagem é a mesma para todos estes casos:

- o código errado;
- o CPF sem código;
- o CPF de quem não trabalha na empresa.

Assim, o quiosque não serve para descobrir quem tem código (ADR-0018). Nada foi gravado, e o erro conta para o bloqueio.

Na prova de vida, a falha de identificação não é um problema: a prova termina com a situação `Recusada` e a mensagem na resposta de 200. No quiosque, a mensagem também é uma só.

## codigo-bloqueado

**429.** O código pessoal deste CPF errou cinco vezes seguidas e está bloqueado por 15 minutos. O cabeçalho `Retry-After` diz quantos segundos faltam, e a mensagem diz até que horas, na hora do estabelecimento. Durante o bloqueio, nem o código certo é aceito. O trabalhador pode marcar pelo rosto ou trocar o código no aplicativo, o que acaba com o bloqueio.

## muitas-provas-de-vida

**503.** Há provas de vida demais ao mesmo tempo no servidor: 64. Cada uma ocupa processador enquanto dura. O cabeçalho `Retry-After` pede 5 segundos. Enquanto isso, o código pessoal continua valendo.

## Sem corpo de problema

- **401:** o pedido veio sem token, ou com um token que não confere: outra chave, outro emissor, vencido.
- **403:** o token é válido, mas o papel não tem acesso à rota. Exemplos:
  - o trabalhador pedindo o AFD;
  - o quiosque pedindo o ponto de alguém;
  - o token que não traz uma empresa e um CPF que conferem;
  - o token do quiosque sem o estabelecimento ou o aparelho, ou com um CPF.
- **415:** os quadros da prova de vida não vieram em `multipart/form-data`.
