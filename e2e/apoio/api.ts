import { expect, type APIRequestContext, type Page } from '@playwright/test';
import { Api } from './pilha';

/*
 * O que os testes pedem direto à API do ensaio: a obra de exemplo, com os
 * acessos que um provedor de identidade daria, e a câmera que o servidor usa.
 */

export interface ObraDeExemplo {
  readonly empresa: string;
  readonly obra: string;
  readonly codigoDoJoao: string;
  readonly tokens: {
    readonly rh: string;
    readonly gestor: string;
    readonly joao: string;
    readonly maria: string;
    readonly quiosque: string;
  };
}

/** Uma construtora nova, com a obra de Santos, o João e a Maria incluídos, e o código do João definido. */
export async function montarAObra(request: APIRequestContext): Promise<ObraDeExemplo> {
  const resposta = await request.post(`${Api}/desenvolvimento/obra-de-exemplo`);
  expect(resposta.status()).toBe(200);

  return (await resposta.json()) as ObraDeExemplo;
}

/** A câmera do servidor: a cabeça de teste, que segue o desafio, ou o reconhecedor de verdade. */
export async function escolherACamera(request: APIRequestContext, camera: 'teste' | 'rosto'): Promise<void> {
  const resposta = await request.put(`${Api}/ensaio/camera`, { data: { camera } });
  expect(resposta.status()).toBe(204);
}

/** Guarda neste navegador o acesso de um papel, como o aplicativo guarda depois da entrada. */
export async function guardarOAcesso(
  page: Page,
  papel: 'quiosque' | 'trabalhador',
  token: string,
): Promise<void> {
  await page.addInitScript(
    ([chave, valor]) => {
      localStorage.setItem(chave, valor);
    },
    [`ponto-facial.token.${papel}`, token] as const,
  );
}
