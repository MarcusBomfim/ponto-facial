import { expect, test } from '@playwright/test';
import { readFile } from 'node:fs/promises';
import { guardarOAcesso, montarAObra } from '../apoio/api';
import { alvosGrandes, fotografar, semProblemasDeAcessibilidade, semRolagemDeLado } from '../apoio/telas';

/*
 * O Meu ponto, no celular do trabalhador (ADR-0020 e ADR-0021): a Maria
 * define o código do quiosque, marca pelo celular e baixa o comprovante; o
 * João autoriza e revoga a biometria, com a confirmação numa janela.
 */

test('a Maria define o código, marca pelo celular e baixa o comprovante em PDF', async ({
  page,
  request,
}) => {
  const obra = await montarAObra(request);
  await guardarOAcesso(page, 'trabalhador', obra.tokens.maria);

  await page.goto('/meu-ponto/');
  await expect(page.getByRole('heading', { name: 'Meu ponto', level: 1 })).toBeVisible();
  await expect(page.getByText('Maria Souza')).toBeVisible();
  await expect(page.getByText('Você ainda não definiu o código.', { exact: false })).toBeVisible();
  await semProblemasDeAcessibilidade(page);
  await alvosGrandes(page);
  await semRolagemDeLado(page);
  await fotografar(page, 'meu-ponto');

  // O código fácil de adivinhar é recusado com o motivo; o outro fica.
  await page.getByLabel('Novo código, com 6 números').fill('123456');
  await page.getByLabel('Repita o código').fill('123456');
  await page.getByRole('button', { name: 'Guardar o código' }).click();
  await expect(
    page.getByText('O código pessoal não pode ser uma sequência, como 123456 ou 654321.'),
  ).toBeVisible();
  await semProblemasDeAcessibilidade(page);

  await page.getByLabel('Novo código, com 6 números').fill('830516');
  await page.getByLabel('Repita o código').fill('830516');
  await page.getByRole('button', { name: 'Guardar o código' }).click();
  await expect(page.getByText('Código guardado. Use-o no quiosque, com o seu CPF.')).toBeVisible();
  await expect(page.getByText(/^O seu código foi definido em \d\d\/\d\d\/\d{4} \d\d:\d\d\./)).toBeVisible();

  // Marca pelo celular: a hora é a do servidor, e o comprovante aparece na lista.
  await page.getByRole('button', { name: 'Marcar agora' }).click();
  await expect(page.getByText(/^Ponto marcado às \d\d:\d\d de \d\d\/\d\d\/\d{4}, NSR 4\./)).toBeVisible();

  const baixar = page.getByRole('button', { name: /^Baixar o comprovante de .*, NSR 4$/ });
  const [download] = await Promise.all([page.waitForEvent('download'), baixar.click()]);
  const pdf = await readFile((await download.path()) ?? '');

  expect(download.suggestedFilename()).toBe('comprovante-000000004.pdf');
  expect(pdf.subarray(0, 5).toString('latin1')).toBe('%PDF-');
});

test('o João autoriza a biometria e revoga, confirmando numa janela', async ({ page, request }) => {
  const obra = await montarAObra(request);
  await guardarOAcesso(page, 'trabalhador', obra.tokens.joao);

  await page.goto('/meu-ponto/');
  await page.getByRole('button', { name: 'Li o termo e autorizo' }).click();
  await expect(page.locator('#termo')).toHaveAttribute('open', '');
  await page.getByRole('button', { name: 'Li o termo e autorizo' }).click();
  await expect(
    page.getByText(/^Você autorizou a biometria em .*, mas ainda não cadastrou o rosto\.$/),
  ).toBeVisible();

  await page.getByRole('button', { name: 'Revogar a autorização' }).click();
  const confirmacao = page.getByRole('dialog', { name: 'Revogar a biometria?' });
  await expect(confirmacao).toBeVisible();
  await semProblemasDeAcessibilidade(page);

  // Desistir devolve o foco ao botão; revogar apaga.
  await confirmacao.getByRole('button', { name: 'Não revogar' }).click();
  await expect(page.getByRole('button', { name: 'Revogar a autorização' })).toBeFocused();

  await page.getByRole('button', { name: 'Revogar a autorização' }).click();
  await confirmacao.getByRole('button', { name: 'Revogar e apagar o rosto' }).click();
  await expect(page.getByText('Biometria revogada. Marque pelo código pessoal.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Li o termo e autorizo' })).toBeVisible();
});

test('sem acesso guardado, o Meu ponto pede o token, e o token vencido não entra', async ({ page }) => {
  await page.goto('/meu-ponto/');
  await expect(page.getByRole('heading', { name: 'Entre no Meu ponto' })).toBeFocused();
  await semProblemasDeAcessibilidade(page);

  await page.getByLabel('Token de acesso').fill('nao.e.um-token');
  await page.getByRole('button', { name: 'Entrar' }).click();
  await expect(page.getByText('O seu acesso venceu ou não vale. Entre de novo.')).toBeVisible();
});
