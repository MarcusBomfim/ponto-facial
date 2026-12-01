namespace PontoFacial.Api.Configuracao;

/// <summary>
/// Os cabeçalhos de segurança de toda resposta: o aplicativo só roda o
/// próprio código, a câmera só abre para ele, e o que a API devolve não fica
/// no cache de ninguém (ADR-0020).
/// </summary>
internal static class CabecalhosDeSeguranca
{
    /// <summary>
    /// Script, estilo e conexão só da própria origem: nenhum script inline,
    /// nenhum de outro site. A imagem do quadro passa por <c>blob:</c>.
    /// </summary>
    public const string PoliticaDeConteudo =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; "
        + "connect-src 'self'; font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    /// <summary>A câmera só para esta origem; o microfone, a localização e o resto, para ninguém.</summary>
    public const string PoliticaDePermissoes = "camera=(self), microphone=(), geolocation=(), payment=(), usb=(), display-capture=()";

    public static IApplicationBuilder UseCabecalhosDeSeguranca(this IApplicationBuilder app) =>
        app.Use((contexto, proximo) =>
        {
            contexto.Response.OnStarting(() =>
            {
                var cabecalhos = contexto.Response.Headers;
                cabecalhos.ContentSecurityPolicy = PoliticaDeConteudo;
                cabecalhos["Permissions-Policy"] = PoliticaDePermissoes;
                cabecalhos.XContentTypeOptions = "nosniff";
                cabecalhos.XFrameOptions = "DENY";
                cabecalhos["Referrer-Policy"] = "no-referrer";
                cabecalhos["Cross-Origin-Opener-Policy"] = "same-origin";

                // O que a API devolve é de uma pessoa: o comprovante, o espelho, o código.
                if (contexto.Request.Path.StartsWithSegments("/api", StringComparison.Ordinal))
                {
                    cabecalhos.CacheControl = "no-store";
                }

                return Task.CompletedTask;
            });

            return proximo(contexto);
        });
}
