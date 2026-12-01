using PontoFacial.Api.Rotas;

namespace PontoFacial.Api.Configuracao;

/// <summary>
/// O caminho de cada pedido e as rotas da API, os mesmos na API de verdade e
/// na API do ensaio, que os testes de ponta a ponta sobem.
/// </summary>
internal static class Aplicacao
{
    public static WebApplication UsarPontoFacial(this WebApplication app)
    {
        app.UseCabecalhosDeSeguranca();
        app.UseExceptionHandler();
        app.UseStatusCodePages();

        // O aplicativo (ADR-0020): páginas e scripts estáticos, servidos pela própria API.
        app.UseDefaultFiles();
        app.UseStaticFiles();

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapOpenApi();
        app.MapCadastro();
        app.MapRegistro();
        app.MapMarcacoes();
        app.MapTratamento();
        app.MapEspelho();
        app.MapArquivos();
        app.MapBiometria();
        app.MapCodigoPessoal();
        app.MapProvasDeVida();
        app.MapQuiosque();

        if (app.Environment.IsDevelopment())
        {
            app.Logger.RotasDeDesenvolvimento();
            app.MapDesenvolvimento();
        }

        return app;
    }
}
