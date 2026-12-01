import { defineConfig, devices } from '@playwright/test';
import { Api, Banco, PastaDasGravacoes, VideoDoRetrato } from './apoio/pilha';

/*
 * O aplicativo inteiro, de verdade: a API do ensaio — a mesma API, com o
 * banco recriado a cada subida e a câmera que o teste escolhe — servindo o
 * quiosque e o Meu ponto, e o Google Chrome instalado na máquina, com a
 * câmera falsa dele. Nada a baixar, aqui ou no CI.
 *
 * Três aparelhos: o tablet da portaria, o celular do trabalhador e o tablet
 * com o retrato da NASA parado diante da câmera.
 */

/** O Chrome abre a câmera sem perguntar, e a câmera é a falsa: um padrão animado, ou o vídeo dado. */
const cameraFalsa = ['--use-fake-ui-for-media-stream', '--use-fake-device-for-media-stream'];

const tablet = {
  ...devices['Desktop Chrome'],
  viewport: { width: 1280, height: 800 },
  hasTouch: true,
  channel: 'chrome',
};

export default defineConfig({
  testDir: './testes',
  timeout: 90_000,
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: Api,
    locale: 'pt-BR',
    timezoneId: 'America/Sao_Paulo',
    permissions: ['camera'],
    trace: 'retain-on-failure',
  },
  projects: [
    { name: 'preparacao', testMatch: /preparacao\.setup\.ts/ },
    {
      name: 'tablet',
      testMatch: /(quiosque|gravacao)\.spec\.ts/,
      use: { ...tablet, launchOptions: { args: cameraFalsa } },
      dependencies: ['preparacao'],
    },
    {
      name: 'celular',
      testMatch: /meu-ponto\.spec\.ts/,
      use: { ...devices['Pixel 7'], channel: 'chrome', launchOptions: { args: cameraFalsa } },
      dependencies: ['preparacao'],
    },
    {
      name: 'retrato',
      testMatch: /retrato\.spec\.ts/,
      use: {
        ...tablet,
        launchOptions: { args: [...cameraFalsa, `--use-file-for-fake-video-capture=${VideoDoRetrato}`] },
      },
      dependencies: ['preparacao'],
    },
  ],
  webServer: {
    name: 'API do ensaio',
    command: 'dotnet run --no-build --no-launch-profile --project ../tests/PontoFacial.Api.Ensaio',
    url: `${Api}/openapi/v1.json`,
    env: {
      ...Object.fromEntries(
        Object.entries(process.env).filter((par): par is [string, string] => par[1] !== undefined),
      ),
      ASPNETCORE_URLS: Api,
      Ensaio__Banco: Banco,
      Desenvolvimento__PastaDasGravacoes: PastaDasGravacoes,
    },
    timeout: 180_000,
  },
});
