using System.Text.RegularExpressions;
using Npgsql;
using PontoFacial.Persistencia.Migracoes;

namespace PontoFacial.Api.Ensaio;

/// <summary>
/// O banco do ensaio: apagado e criado de novo a cada subida, migrado pelo
/// dono, e com um usuário da aplicação que só tem o papel
/// <c>ponto_aplicacao</c>, como em produção. A segurança por linha vale no
/// ensaio também: o dono passaria por cima dela.
/// </summary>
internal static partial class BancoDoEnsaio
{
    public const string Usuario = "ponto_ensaio";

    public const string Senha = "ponto-ensaio";

    /// <summary>Recria o banco da conexão dada e devolve a conexão do usuário da aplicação.</summary>
    public static async Task<string> Preparar(string conexaoDoDono)
    {
        var dono = new NpgsqlConnectionStringBuilder(conexaoDoDono);
        var nome = dono.Database is { } banco && NomeSimples().IsMatch(banco)
            ? banco
            : throw new InvalidOperationException("O banco do ensaio tem um nome só de letras minúsculas, números e sublinhados, como ponto_e2e.");

        await using (var servidor = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(conexaoDoDono) { Database = "postgres" }.ConnectionString))
        {
            await Executar(servidor, $"drop database if exists {nome} with (force)");
            await Executar(servidor, $"create database {nome}");
        }

        await using (var fonte = NpgsqlDataSource.Create(conexaoDoDono))
        {
            await Migrador.Aplicar(fonte);
            await Executar(
                fonte,
                $"""
                do $$
                begin
                    if not exists (select from pg_roles where rolname = '{Usuario}') then
                        create role {Usuario} login password '{Senha}';
                    end if;
                end
                $$;
                grant ponto_aplicacao to {Usuario};
                """);
        }

        return new NpgsqlConnectionStringBuilder(conexaoDoDono) { Username = Usuario, Password = Senha }.ConnectionString;
    }

    private static async Task Executar(NpgsqlDataSource fonte, string sql)
    {
        await using var comando = fonte.CreateCommand(sql);
        await comando.ExecuteNonQueryAsync();
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex NomeSimples();
}
