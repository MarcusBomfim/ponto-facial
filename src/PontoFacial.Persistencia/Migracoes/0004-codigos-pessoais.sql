-- 0004 — O código pessoal de cada trabalhador, com que ele se identifica no
-- quiosque sem biometria (ADR-0018).

-- O código não fica: fica o PBKDF2 dele, com um sal por linha e a pimenta,
-- que mora fora do banco. A linha também conta os erros seguidos; no quinto,
-- o código fica bloqueado por um tempo, e quem tenta adivinhar não passa de
-- poucas tentativas por hora.
create table ponto.codigos_pessoais (
    empregador_id uuid not null,
    cpf char(11) not null,
    sal bytea not null,
    iteracoes integer not null,
    hash bytea not null,
    definido_em timestamptz not null,
    erros_seguidos smallint not null default 0,
    bloqueado_ate timestamptz,
    constraint pk_codigos_pessoais primary key (empregador_id, cpf),
    constraint fk_codigos_pessoais_trabalhadores foreign key (empregador_id, cpf) references ponto.trabalhadores (empregador_id, cpf),
    constraint ck_codigos_pessoais_sal check (length(sal) = 16),
    constraint ck_codigos_pessoais_hash check (length(hash) = 32),
    constraint ck_codigos_pessoais_iteracoes check (iteracoes >= 100000),
    constraint ck_codigos_pessoais_erros check (erros_seguidos between 0 and 5)
);

comment on table ponto.codigos_pessoais is 'O código pessoal de cada trabalhador, guardado com sal e pimenta, e os erros seguidos de quem tenta adivinhá-lo.';

alter table ponto.codigos_pessoais enable row level security;
alter table ponto.codigos_pessoais force row level security;
create policy pl_codigos_pessoais_da_empresa on ponto.codigos_pessoais
    using (empregador_id = ponto.empresa_atual()) with check (empregador_id = ponto.empresa_atual());

-- O trabalhador troca o código quando quiser, e o RH apaga o que ele
-- esqueceu; a conferência conta os erros.
grant select, insert, delete on ponto.codigos_pessoais to ponto_aplicacao;
grant update (sal, iteracoes, hash, definido_em, erros_seguidos, bloqueado_ate) on ponto.codigos_pessoais to ponto_aplicacao;
