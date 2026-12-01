import { AxeBuilder } from '@axe-core/playwright';
import { expect, type Page } from '@playwright/test';

/*
 * O que os testes conferem em toda tela (ADR-0021): o axe, sem rolar de lado,
 * alvos grandes, o foco no título de cada passo, e a voz que só anota o que
 * diria.
 */

/**
 * A tela pelo axe, no navegador de verdade: as WCAG 2.2 até o nível AA e, do
 * AAA, o contraste de 7:1, para quem não enxerga bem de perto e para a tela
 * do quiosque no sol da portaria. Também as boas práticas.
 */
export async function semProblemasDeAcessibilidade(page: Page): Promise<void> {
  const resultado = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa', 'best-practice'])
    .analyze();
  const aaa = await new AxeBuilder({ page }).withRules(['color-contrast-enhanced']).analyze();
  const problemas = [...resultado.violations, ...aaa.violations].map(
    (violacao) =>
      `${violacao.id}: ${violacao.help} — ${violacao.nodes.map((no) => no.target.join(' ')).join(', ')}`,
  );

  expect(problemas).toEqual([]);
}

/**
 * Nada vaza para os lados: sem rolar de lado, mesmo numa tela de 320 pixels
 * (WCAG 1.4.10). O texto de cada botão cabe no botão: a fonte do Linux é mais
 * larga que a do Windows, e o texto que vaza do botão aqui vaza da tela lá.
 */
export async function semRolagemDeLado(page: Page): Promise<void> {
  const larguras = await page.evaluate(() => ({
    pagina: document.documentElement.scrollWidth,
    tela: document.documentElement.clientWidth,
    vazados: [...document.querySelectorAll<HTMLElement>('button, a.botao')]
      .filter((elemento) => elemento.checkVisibility() && elemento.scrollWidth > elemento.clientWidth)
      .map(
        (elemento) =>
          `${elemento.textContent.trim()}: ${elemento.scrollWidth}px em ${elemento.clientWidth}px`,
      ),
  }));

  expect(larguras.vazados).toEqual([]);
  expect(larguras.pagina).toBeLessThanOrEqual(larguras.tela);
}

/** Todo botão visível tem pelo menos 48 pixels de altura: o dedo acerta, até de luva. */
export async function alvosGrandes(page: Page): Promise<void> {
  const pequenos = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>('button, a.botao')]
      .filter((elemento) => elemento.checkVisibility() && elemento.getBoundingClientRect().height < 48)
      .map((elemento) => `${elemento.textContent.trim()}: ${elemento.getBoundingClientRect().height}px`),
  );

  expect(pequenos).toEqual([]);
}

/** O foco foi para o título do passo: quem usa leitor de tela ouve onde está. A volta ao começo do quiosque leva até 30 segundos. */
export async function focoNoTitulo(page: Page, titulo: string): Promise<void> {
  await expect(page.getByRole('heading', { name: titulo })).toBeFocused({ timeout: 30_000 });
}

/** Com IMAGENS=1, a tela vai para o README, em docs/imagens. */
export async function fotografar(page: Page, nome: string): Promise<void> {
  if (process.env.IMAGENS === '1') {
    await page.screenshot({ path: `../docs/imagens/${nome}.png`, fullPage: true, scale: 'css' });
  }
}

/** Uma voz que não fala, só anota o que diria: para o teste ouvir sem som. */
export async function vozQueAnota(page: Page): Promise<void> {
  await page.addInitScript(() => {
    const ditas: string[] = [];

    class Fala {
      lang = '';
      rate = 1;

      constructor(readonly text: string) {}
    }

    Object.assign(window, { ditas, SpeechSynthesisUtterance: Fala });
    Object.defineProperty(window, 'speechSynthesis', {
      value: { speak: (fala: Fala) => ditas.push(fala.text), cancel: () => undefined, getVoices: () => [] },
    });
  });
}

/** O que a voz disse até agora. */
export async function oQueFoiDito(page: Page): Promise<string[]> {
  return page.evaluate(() => (window as unknown as { ditas: string[] }).ditas);
}
