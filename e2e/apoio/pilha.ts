import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

/*
 * Onde a pilha dos testes de ponta a ponta roda: a API do ensaio, que o
 * próprio Playwright sobe na porta 5391, para não esbarrar na API de
 * desenvolvimento, na 5390. Ela serve o aplicativo também.
 */

export const Api = 'http://localhost:5391';

/**
 * O banco dos testes: o do CI, ou o PostgreSQL de desenvolvimento do README,
 * na porta 55440. A API do ensaio apaga e recria o banco ponto_e2e ao subir.
 */
export const Banco =
  process.env.E2E_BANCO ??
  'Host=localhost;Port=55440;Database=ponto_e2e;Username=postgres;Password=postgres-desenvolvimento';

/** O vídeo do retrato da NASA que a câmera falsa do Chrome mostra, baixado da API do ensaio na preparação. */
export const VideoDoRetrato = resolve(import.meta.dirname, '..', '.estado', 'retrato.y4m');

/**
 * Onde a página de gravação grava as provas nos testes: na pasta temporária
 * do sistema, porque a API recusa pasta dentro do repositório (ADR-0022).
 */
export const PastaDasGravacoes = join(tmpdir(), 'ponto-facial-e2e-gravacoes');
