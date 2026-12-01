# ADR-0019 — O rosto identifica na hora em que a marcação entra na fila, e o cadastro do rosto vem de provas de vida

**Status:** aceita

## Contexto

Até a Parte 6, a marcação pelo rosto existia só no domínio, e a hora da identificação era a do fim da prova de vida. A Parte 6 passou a ler a hora da marcação dentro da fila do estabelecimento (ADR-0017). Duas marcações juntas na virada do minuto não fazem mais o relógio do registro voltar. A marcação pelo rosto ficou de fora dessa regra, porque ainda não tinha rota.

Com a câmera, a ordem dos acontecimentos é esta:

1. o último quadro chega;
2. a prova termina;
3. o rosto é conferido com o cadastro;
4. a marcação entra na fila.

Se a hora da marcação for a do último quadro, uma marcação que entrou na fila antes pode ter hora posterior. Aí o registro recusaria a seguinte, por voltar no tempo.

O cadastro tem a mesma pergunta pelo outro lado. Na Parte 2, ele recebia três vetores soltos, que podiam sair de três fotos. A ADR-0009 fechou a porta da foto na marcação, mas não no cadastro.

## Decisão

1. **A identificação pelo rosto recebe a hora da marcação.** `IdentificacaoDoTrabalhador.PorRosto(autorizacao, conferencia, em)` usa como hora da marcação a do relógio lido na fila, como a marcação pelo código.
2. **A prova vale por 30 segundos.** A hora da marcação não pode ser anterior ao fim da prova, nem passar dele em mais de 30 segundos. Esse tempo cobre a conferência e a espera na fila. Uma prova mais velha já não diz quem está diante do coletor.
3. **A autorização tem de valer na captura e na marcação.** Revogada no meio, o rosto não identifica, e o código pessoal continua valendo.
4. **O cadastro pelo coletor sai de duas provas de vida aprovadas.** `CadastroFacial.Cadastrar(autorizacao, provas, limiar, em)` toma o rosto do começo e o do fim de cada prova. São quatro capturas, que passam pelas mesmas conferências das capturas soltas: o mesmo reconhecedor, todas conferindo entre si, e a média no fim. Uma prova recusada, ou feita depois do cadastro, recusa o cadastro.

## Consequências

- O relógio do registro nunca volta, qualquer que seja o meio de identificação. A marcação pelo rosto e a pelo código passam pela mesma fila, com a mesma regra.
- O rosto cadastrado é o de quem estava diante da câmera e fez os movimentos. A ISO/IEC 30107-3 pede a detecção de ataque também no cadastro, e não só na verificação.
- O cadastro leva o tempo de duas provas, uns 20 segundos. Ele é feito uma vez, e a média de quatro capturas é mais estável que a de três.
- A forma antiga, com as capturas soltas, continua no domínio para a calibração e para os testes. A API só cadastra pelas provas.
