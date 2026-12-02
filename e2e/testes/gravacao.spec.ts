import { expect, test } from '@playwright/test';
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { PastaDasGravacoes } from '../apoio/pilha';
import {
  alvosGrandes,
  semProblemasDeAcessibilidade,
  semProblemasDeAcessibilidadeNaProva,
} from '../apoio/telas';

/*
 * A página de gravação, só em desenvolvimento (ADR-0022): a prova de vida
 * com a câmera do Chrome, gravada na pasta das gravações com a condição
 * anotada, e o resultado na tela. A câmera do servidor é a cabeça de teste.
 */

/** A prova gravada por último: a pasta mais nova. */
function ultimaSessao(): string {
  const pastas = readdirSync(PastaDasGravacoes).map((nome) => join(PastaDasGravacoes, nome));

  return pastas.sort((a, b) => statSync(b).mtimeMs - statSync(a).mtimeMs)[0] ?? '';
}

test('a página de gravação grava uma prova com a câmera do Chrome e mostra o relevo de cada movimento', async ({
  page,
}) => {
  await page.goto('/gravar/');
  await expect(page.getByRole('heading', { name: 'Gravar provas de vida', level: 1 })).toBeVisible();
  await expect(
    page.getByText(/^(\d+ provas gravadas|1 prova gravada) em .*; (\d+ aprovadas|1 aprovada)\.$/),
  ).toBeVisible();
  await semProblemasDeAcessibilidade(page);
  await alvosGrandes(page);

  await page.getByLabel('Condição desta prova').fill('luz de frente, sem óculos');
  await page.getByRole('button', { name: 'Gravar uma prova' }).click();

  await expect(page.locator('#instrucao')).toHaveText(/^(Vire|Levante|Abaixe) o rosto devagar/);
  await semProblemasDeAcessibilidadeNaProva(page);

  await expect(page.locator('#ultima')).toHaveText(
    /^Aprovada, menor relevo \d,\d{3} \((esquerda|direita|cima|baixo) \d,\d{3}/,
    { timeout: 30_000 },
  );
  await expect(page.getByRole('button', { name: 'Gravar uma prova' })).toBeFocused();
  await expect(
    page.getByRole('list', { name: 'Provas desta página' }).getByRole('listitem').first(),
  ).toHaveText(/^luz de frente, sem óculos: Aprovada/);

  // A pasta da prova tem os quadros, um tempo para cada um e o resultado com a condição.
  const sessao = ultimaSessao();
  const descricao = readFileSync(join(sessao, 'sessao.txt'), 'utf8');
  const quadros = readdirSync(sessao).filter((nome) => nome.endsWith('.jpg'));
  const tempos = readFileSync(join(sessao, 'tempos.txt'), 'utf8').trim().split(/\r?\n/);

  expect(descricao).toContain('condicao=luz de frente, sem óculos\n');
  expect(descricao).toContain('resultado=Aprovada\n');
  expect(tempos).toHaveLength(quadros.length);
  expect(existsSync(join(sessao, '0000.jpg'))).toBe(true);
});
