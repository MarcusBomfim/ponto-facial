import { expect, test } from '@playwright/test';
import { escolherACamera, guardarOAcesso, montarAObra } from '../apoio/api';
import { focoNoTitulo, fotografar, semProblemasDeAcessibilidade } from '../apoio/telas';

/*
 * O retrato da NASA parado diante da câmera do Chrome, e o reconhecedor de
 * verdade no servidor: o YuNet acha o rosto de frente, a prova começa e pede
 * o primeiro movimento, e o retrato não mexe. O tempo esgota, e o quiosque
 * oferece o código pessoal.
 */

test.afterEach(async ({ request }) => {
  await escolherACamera(request, 'teste');
});

test('o retrato parado começa a prova, esgota o tempo, e o João marca pelo código', async ({
  page,
  request,
}) => {
  const obra = await montarAObra(request);
  await guardarOAcesso(page, 'quiosque', obra.tokens.quiosque);
  await escolherACamera(request, 'rosto');

  await page.goto('/quiosque/');
  await page.getByLabel('Digite o seu CPF').fill('52998224725');
  await page.getByLabel('Digite o seu CPF').press('Enter');
  await page.getByRole('button', { name: 'Pelo rosto', exact: true }).click();

  await expect(page.locator('#instrucao')).toHaveText(/^(Vire|Levante|Abaixe) o rosto devagar/);
  await expect(page.locator('#seta')).toHaveText(/^[←→↑↓]$/);
  await fotografar(page, 'quiosque-prova-de-vida');

  await focoNoTitulo(page, 'Não deu para marcar');
  await expect(
    page.getByText('O movimento não foi feito a tempo. Tente de novo, seguindo a instrução da tela.'),
  ).toBeVisible();
  await semProblemasDeAcessibilidade(page);

  await page.getByRole('button', { name: 'Marcar pelo código pessoal' }).click();
  await page.getByLabel('Digite os 6 números do seu código').fill(obra.codigoDoJoao);
  await page.getByLabel('Digite os 6 números do seu código').press('Enter');

  await focoNoTitulo(page, 'Ponto marcado');
});
