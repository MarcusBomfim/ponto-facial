import { test as preparacao } from '@playwright/test';
import { mkdir, writeFile } from 'node:fs/promises';
import { dirname } from 'node:path';
import { escolherACamera } from '../apoio/api';
import { Api, VideoDoRetrato } from '../apoio/pilha';

/*
 * Antes dos aparelhos: o vídeo do retrato da NASA, que a câmera falsa do
 * Chrome do tablet com o retrato mostra, e a câmera do servidor na cabeça de
 * teste.
 */

preparacao('o vídeo do retrato e a câmera de teste', async ({ request }) => {
  const video = await request.get(`${Api}/ensaio/retrato.y4m`);
  await mkdir(dirname(VideoDoRetrato), { recursive: true });
  await writeFile(VideoDoRetrato, await video.body());

  await escolherACamera(request, 'teste');
});
