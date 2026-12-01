using PontoFacial.Api.Configuracao;
using PontoFacial.Api.Ensaio;
using PontoFacial.Api.Vivacidade;

// A API do ensaio: a mesma API, no ambiente Development, com o banco recriado
// e migrado a cada subida, e a câmera que o teste escolhe. A configuração é a
// da API — o appsettings.json dela vem junto na compilação —, e o banco chega
// por variável de ambiente (Ensaio__Banco).
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
    WebRootPath = PastaDoAplicativo(),
    EnvironmentName = Environments.Development,
});

var conexao = await BancoDoEnsaio.Preparar(
    builder.Configuration["Ensaio:Banco"] ?? throw new InvalidOperationException("Falta Ensaio:Banco: a conexão do dono do PostgreSQL dos testes de ponta a ponta."));
builder.Configuration.AddInMemoryCollection([new("Banco:Conexao", conexao)]);

builder.Services.AdicionarPontoFacial(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<CameraDoEnsaio>();
builder.Services.AddSingleton<IFabricaDeProvas>(servicos => servicos.GetRequiredService<CameraDoEnsaio>());

var app = builder.Build();

// Só aqui, e sem token: o teste escolhe a câmera e baixa o vídeo do retrato.
app.MapPut("/ensaio/camera", (CameraEscolhida escolha, CameraDoEnsaio camera) =>
{
    camera.Escolher(escolha.Camera);

    return TypedResults.NoContent();
}).ExcludeFromDescription();

app.MapGet("/ensaio/retrato.y4m", () => TypedResults.File(VideoDoRetrato.EmY4m(), "application/octet-stream", "retrato.y4m")).ExcludeFromDescription();

app.UsarPontoFacial();

await app.RunAsync();

// O wwwroot da API, no repositório: subindo das pastas do build até a da solução.
static string PastaDoAplicativo()
{
    for (var pasta = new DirectoryInfo(AppContext.BaseDirectory); pasta is not null; pasta = pasta.Parent)
    {
        if (File.Exists(Path.Combine(pasta.FullName, "PontoFacial.slnx")))
        {
            return Path.Combine(pasta.FullName, "src", "PontoFacial.Api", "wwwroot");
        }
    }

    throw new InvalidOperationException("A API do ensaio roda de dentro do repositório: não achei o PontoFacial.slnx acima de " + AppContext.BaseDirectory);
}

/// <param name="Camera">"teste", a cabeça de teste; "rosto", o reconhecedor de verdade.</param>
internal sealed record CameraEscolhida(string Camera);
