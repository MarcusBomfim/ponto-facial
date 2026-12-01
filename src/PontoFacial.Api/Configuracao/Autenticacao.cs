using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using PontoFacial.Dominio.Documentos;

namespace PontoFacial.Api.Configuracao;

/// <summary>
/// Quem chama a API, pelo token: a empresa, o CPF e o papel — RH, gestor ou
/// trabalhador (ADR-0017).
/// </summary>
internal static class Autenticacao
{
    public const string Rh = "rh";

    public const string Gestor = "gestor";

    public const string Trabalhador = "trabalhador";

    /// <summary>
    /// O tablet da portaria: um coletor de um estabelecimento, sem pessoa. O
    /// trabalhador se identifica nele pelo CPF e pelo rosto ou pelo código
    /// pessoal (ADR-0020).
    /// </summary>
    public const string Quiosque = "quiosque";

    /// <summary>A política do quiosque: marca no estabelecimento dele, e mais nada.</summary>
    public const string SoQuiosque = "so-quiosque";

    /// <summary>A política da prova de vida: o trabalhador no aparelho dele, ou o quiosque.</summary>
    public const string TrabalhadorOuQuiosque = "trabalhador-ou-quiosque";

    public const string ClaimDoEstabelecimento = "estabelecimento";

    /// <summary>Qual aparelho é o quiosque, quando o emissor diz.</summary>
    public const string ClaimDoAparelho = "sub";

    /// <summary>A política do RH: cadastra, trata, gera os arquivos.</summary>
    public const string SoRh = "so-rh";

    /// <summary>A política de quem lê o ponto dos outros: o RH e o gestor.</summary>
    public const string RhOuGestor = "rh-ou-gestor";

    /// <summary>A política de quem marca o ponto e cuida da própria biometria.</summary>
    public const string SoTrabalhador = "so-trabalhador";

    /// <summary>Qualquer papel da empresa: o que muda é o que cada um vê.</summary>
    public const string QualquerPapel = "qualquer-papel";

    public const string ClaimDaEmpresa = "empresa";

    public const string ClaimDoCpf = "cpf";

    public const string ClaimDoPapel = "role";

    /// <summary>A chave que confere os tokens: a da configuração, ou, em desenvolvimento, a derivada da semente pública.</summary>
    public static byte[] ChaveDosTokens(IConfiguration configuracao, IHostEnvironment ambiente) =>
        configuracao["Autenticacao:Chave"] is { Length: > 0 } base64
            ? Convert.FromBase64String(base64)
            : ambiente.IsDevelopment()
                ? Servicos.ChaveDeDesenvolvimento("jwt")
                : throw new InvalidOperationException("Falta Autenticacao:Chave, a chave que confere os tokens.");

    public static IServiceCollection AdicionarAutenticacao(this IServiceCollection servicos, IConfiguration configuracao, IHostEnvironment ambiente)
    {
        var chave = ChaveDosTokens(configuracao, ambiente);

        servicos
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(opcoes =>
            {
                opcoes.MapInboundClaims = false;
                opcoes.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Servicos.Obrigatorio(configuracao, "Autenticacao:Emissor"),
                    ValidAudience = Servicos.Obrigatorio(configuracao, "Autenticacao:Publico"),
                    IssuerSigningKey = new SymmetricSecurityKey(chave),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    RoleClaimType = ClaimDoPapel,
                    NameClaimType = ClaimDoCpf,
                    ClockSkew = TimeSpan.FromSeconds(30),
                };
            });

        servicos
            .AddAuthorizationBuilder()
            .AddPolicy(SoRh, politica => Da(politica).RequireRole(Rh))
            .AddPolicy(RhOuGestor, politica => Da(politica).RequireRole(Rh, Gestor))
            .AddPolicy(SoTrabalhador, politica => Da(politica).RequireRole(Trabalhador))
            .AddPolicy(QualquerPapel, politica => Da(politica).RequireRole(Rh, Gestor, Trabalhador))
            .AddPolicy(SoQuiosque, politica => DoQuiosque(politica))
            .AddPolicy(TrabalhadorOuQuiosque, politica => politica
                .RequireAuthenticatedUser()
                .RequireAssertion(contexto => contexto.User.IsInRole(Quiosque) ? QuiosqueConfere(contexto.User) : contexto.User.IsInRole(Trabalhador) && PessoaConfere(contexto.User)));

        return servicos;
    }

    /// <summary>O estabelecimento do quiosque: onde ele marca.</summary>
    public static Guid Estabelecimento(this ClaimsPrincipal usuario) => Guid.Parse(usuario.FindFirstValue(ClaimDoEstabelecimento)!);

    /// <summary>
    /// O quiosque tem a empresa e o estabelecimento, e não tem CPF: ele não é
    /// ninguém, é o tablet da portaria.
    /// </summary>
    private static AuthorizationPolicyBuilder DoQuiosque(AuthorizationPolicyBuilder politica) =>
        politica
            .RequireAuthenticatedUser()
            .RequireRole(Quiosque)
            .RequireAssertion(contexto => QuiosqueConfere(contexto.User));

    /// <summary>
    /// O quiosque diz qual aparelho é: dois tablets no mesmo estabelecimento
    /// fazem provas de vida ao mesmo tempo, cada um a sua.
    /// </summary>
    private static bool QuiosqueConfere(ClaimsPrincipal usuario) =>
        Guid.TryParse(usuario.FindFirstValue(ClaimDaEmpresa), out _)
        && Guid.TryParse(usuario.FindFirstValue(ClaimDoEstabelecimento), out _)
        && !string.IsNullOrWhiteSpace(usuario.FindFirstValue(ClaimDoAparelho))
        && usuario.FindFirstValue(ClaimDoCpf) is null
        && !usuario.IsInRole(Rh) && !usuario.IsInRole(Gestor) && !usuario.IsInRole(Trabalhador);

    private static bool PessoaConfere(ClaimsPrincipal usuario) =>
        Guid.TryParse(usuario.FindFirstValue(ClaimDaEmpresa), out _)
        && usuario.FindFirstValue(ClaimDoCpf) is { } cpf
        && CpfConfere(cpf);

    /// <summary>A empresa do token, em nome de quem tudo se lê e grava.</summary>
    public static Guid Empresa(this ClaimsPrincipal usuario) => Guid.Parse(usuario.FindFirstValue(ClaimDaEmpresa)!);

    /// <summary>O CPF de quem chama: o trabalhador que marca, ou o responsável no RH.</summary>
    public static Cpf Cpf(this ClaimsPrincipal usuario) => Dominio.Documentos.Cpf.De(usuario.FindFirstValue(ClaimDoCpf)!);

    /// <summary>Se quem chama é o próprio trabalhador, e não o RH nem o gestor.</summary>
    public static bool SoPodeVerOProprio(this ClaimsPrincipal usuario) => !usuario.IsInRole(Rh) && !usuario.IsInRole(Gestor);

    /// <summary>Todo papel precisa de um token com a empresa e um CPF que confere.</summary>
    private static AuthorizationPolicyBuilder Da(AuthorizationPolicyBuilder politica) =>
        politica
            .RequireAuthenticatedUser()
            .RequireAssertion(contexto => PessoaConfere(contexto.User) && !contexto.User.IsInRole(Quiosque));

    private static bool CpfConfere(string cpf)
    {
        try
        {
            Dominio.Documentos.Cpf.De(cpf);

            return true;
        }
        catch (Dominio.Comum.ExcecaoDeDominio)
        {
            return false;
        }
    }
}
