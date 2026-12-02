import { expect, test, type Page } from '@playwright/test';
import { guardarOAcesso, montarAObra } from '../apoio/api';
import {
  alvosGrandes,
  focoNoTitulo,
  fotografar,
  oQueFoiDito,
  semProblemasDeAcessibilidade,
  semProblemasDeAcessibilidadeNaProva,
  semRolagemDeLado,
  vozQueAnota,
} from '../apoio/telas';

/*
 * O tablet da portaria, em modo quiosque (ADR-0020 e ADR-0021): o João marca
 * pelo código só com o teclado, cadastra o rosto no Meu ponto e marca pelo
 * rosto com a câmera do Chrome, e a Maria, sem biometria, é mandada para o
 * código. A câmera do servidor é a cabeça de teste: o Chrome manda quadros de
 * verdade, e a cabeça faz os movimentos por eles.
 */

const instrucaoDeMovimento = /^(Vire o rosto devagar|Levante o rosto devagar|Abaixe o rosto devagar)/;

async function digitarNoTeclado(page: Page, digitos: string): Promise<void> {
  for (const digito of digitos) {
    await page
      .getByRole('group', { name: /^Teclado numérico/ })
      .getByRole('button', { name: digito, exact: true })
      .click();
  }
}

test('pela página inicial, a obra de exemplo vira o quiosque, e o João marca pelo código só com o teclado', async ({
  page,
}) => {
  await page.goto('/');
  await semProblemasDeAcessibilidade(page);
  await page.getByRole('button', { name: 'Montar a obra de exemplo' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText(/^Obra montada\./)).toBeVisible();

  await page.goto('/quiosque/');
  await focoNoTitulo(page, 'Marque o seu ponto');
  await expect(page.getByText('Rua das Palmeiras, 100 - Santos/SP')).toBeVisible();
  await semProblemasDeAcessibilidade(page);
  await alvosGrandes(page);
  await fotografar(page, 'quiosque-cpf');

  // Do título, a tecla Tab leva ao CPF; o Enter manda.
  await page.keyboard.press('Tab');
  await expect(page.getByLabel('Digite o seu CPF')).toBeFocused();
  await page.keyboard.type('52998224725');
  await expect(page.getByLabel('Digite o seu CPF')).toHaveValue('529.982.247-25');
  await page.keyboard.press('Enter');

  await focoNoTitulo(page, 'Como você quer marcar?');
  await semProblemasDeAcessibilidade(page);
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  await expect(page.getByRole('button', { name: 'Pelo código pessoal' })).toBeFocused();
  await page.keyboard.press('Enter');

  await focoNoTitulo(page, 'Código pessoal');
  await page.keyboard.press('Tab');
  await page.keyboard.type('111111');
  await page.keyboard.press('Enter');

  const codigo = page.getByLabel('Digite os 6 números do seu código');
  await expect(
    page.getByText('O CPF ou o código pessoal não confere. Confira e tente de novo.'),
  ).toBeVisible();
  await expect(codigo).toBeFocused();
  await expect(codigo).toHaveAttribute('aria-invalid', 'true');
  await expect(codigo).toHaveValue('');
  await semProblemasDeAcessibilidade(page);

  await page.keyboard.type('402719');
  await page.keyboard.press('Enter');

  await focoNoTitulo(page, 'Ponto marcado');
  await expect(page.getByText(/^João, o seu ponto foi marcado às \d\d:\d\d\.$/)).toBeVisible();
  await expect(page.getByRole('definition').filter({ hasText: 'João da Silva' })).toBeVisible();
  await semProblemasDeAcessibilidade(page);
  await fotografar(page, 'quiosque-marcado');

  // Sem uso, aos 10 segundos a tela avisa, dá 20 segundos para ficar, e volta ao começo sem nada do João.
  // O relógio é o de verdade: o axe precisa dele andando.
  const aviso = page.getByRole('alertdialog');
  await expect(aviso).toContainText('Sem uso: esta tela volta ao começo em 20 segundos.', {
    timeout: 15_000,
  });
  await expect(page.getByRole('button', { name: 'Continuar aqui' })).toBeFocused();
  await semProblemasDeAcessibilidade(page);

  await focoNoTitulo(page, 'Marque o seu ponto');
  await expect(page.getByLabel('Digite o seu CPF')).toHaveValue('');
  await expect(aviso).toBeHidden();
});

test('o João cadastra o rosto no Meu ponto e marca pelo rosto no quiosque, com a câmera do Chrome e a voz ligada', async ({
  page,
  request,
}) => {
  const obra = await montarAObra(request);
  await guardarOAcesso(page, 'trabalhador', obra.tokens.joao);
  await guardarOAcesso(page, 'quiosque', obra.tokens.quiosque);
  await vozQueAnota(page);

  // No Meu ponto: o termo, a autorização e as duas provas de vida.
  await page.goto('/meu-ponto/');
  await page.getByRole('button', { name: 'Li o termo e autorizo' }).click();
  await expect(page.getByText('Leia o termo abaixo e aperte de novo para autorizar.')).toBeVisible();
  await page.getByRole('button', { name: 'Li o termo e autorizo' }).click();
  await expect(page.getByText('Biometria autorizada. Agora cadastre o rosto.')).toBeVisible();

  await page.getByRole('button', { name: 'Cadastrar o rosto' }).click();
  const camera = page.getByRole('dialog', { name: 'Prova de vida' });
  await expect(camera).toBeVisible();
  await expect(camera.getByText(instrucaoDeMovimento)).toBeVisible();
  await semProblemasDeAcessibilidadeNaProva(page);
  await expect(camera.getByText('Prova 2 de 2')).toBeVisible({ timeout: 30_000 });
  await expect(
    page.getByText('Rosto cadastrado. Agora você pode marcar pelo rosto, aqui e no quiosque.'),
  ).toBeVisible({
    timeout: 30_000,
  });
  await expect(camera).toBeHidden();

  // No quiosque: o CPF pelo teclado da tela, o rosto, e a voz dizendo cada passo.
  await page.goto('/quiosque/');
  await page.getByRole('button', { name: 'Ouvir as instruções' }).click();
  await expect(page.getByRole('button', { name: 'Ouvir as instruções' })).toHaveAttribute(
    'aria-pressed',
    'true',
  );
  await digitarNoTeclado(page, '52998224725');
  await page.getByRole('button', { name: 'Continuar', exact: true }).click();
  await page.getByRole('button', { name: 'Pelo rosto', exact: true }).click();

  await focoNoTitulo(page, 'Prova de vida');
  await expect(page.locator('#instrucao')).toHaveText(instrucaoDeMovimento);
  await expect(page.locator('#seta')).toHaveText(/^[←→↑↓]$/);
  await semProblemasDeAcessibilidadeNaProva(page);

  await focoNoTitulo(page, 'Ponto marcado');
  await expect(page.getByText(/^João, o seu ponto foi marcado às/)).toBeVisible();
  expect(
    (await oQueFoiDito(page)).filter((frase) => instrucaoDeMovimento.test(frase)).length,
  ).toBeGreaterThanOrEqual(3);

  // A câmera fechou: nenhuma trilha ligada depois da prova.
  expect(
    await page.evaluate(() => (document.querySelector('video') as HTMLVideoElement).srcObject),
  ).toBeNull();
});

test('a Maria, sem biometria, tenta pelo rosto, e o quiosque a manda para o código sem dizer por quê', async ({
  page,
  request,
}) => {
  const obra = await montarAObra(request);
  await guardarOAcesso(page, 'quiosque', obra.tokens.quiosque);

  await page.goto('/quiosque/');
  await digitarNoTeclado(page, '11144477735');
  await page.getByRole('button', { name: 'Continuar', exact: true }).click();
  await page.getByRole('button', { name: 'Pelo rosto', exact: true }).click();

  await focoNoTitulo(page, 'Não deu para marcar');
  await expect(
    page.getByText('O rosto não confirmou quem você é. Tente de novo ou marque pelo código pessoal.'),
  ).toBeVisible();
  await semProblemasDeAcessibilidade(page);

  await page.getByRole('button', { name: 'Marcar pelo código pessoal' }).click();
  await focoNoTitulo(page, 'Código pessoal');
});

test('o quiosque cabe num celular de 320 pixels, sem rolar de lado', async ({ page, request }) => {
  const obra = await montarAObra(request);
  await guardarOAcesso(page, 'quiosque', obra.tokens.quiosque);
  await page.setViewportSize({ width: 320, height: 640 });

  await page.goto('/quiosque/');
  await focoNoTitulo(page, 'Marque o seu ponto');
  await semRolagemDeLado(page);
  await semProblemasDeAcessibilidade(page);
});
