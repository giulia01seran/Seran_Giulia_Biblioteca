using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;
using Biblioteca.Data;
using Biblioteca.Api;
using Scalar.AspNetCore;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.Extensions.ML;
using Biblioteca.Services;
// Laboratorul 1 - Proiectul initial Biblioteca
var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration
    .GetConnectionString("LibraryContext")
    ?? throw new InvalidOperationException(
        "Connection string 'LibraryContext' not found.");

builder.Services.AddDbContext<LibraryContext>(
    options => options.UseSqlServer(connectionString));

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddValidation();
builder.Services.AddOpenApi();

// Laboratorul 3 - Integrarea modelului AI local
IChatClient chat = new OllamaApiClient(
    new Uri("http://localhost:11434"),
    "llama3.2");

builder.Services.AddChatClient(chat);

// Laboratorul 4 - Sistem de recomandari ML.NET
builder.Services
    .AddPredictionEnginePool<BookRating, BookRatingPrediction>()
    .FromFile(
        modelName: "BookRecommender",
        filePath: "MLModels/BookRecommender.zip",
        watchForChanges: true);
builder.Services.AddScoped<RecommenderTrainer>();
builder.Services.AddPredictionEnginePool<BookText, GenrePrediction>()
    .FromFile(
        modelName: "GenreClassifier",
        filePath: "MLModels/GenreClassifier.zip",
        watchForChanges: true);
builder.Services.AddGrpc();
builder.Services.AddScoped<RecommendationService>();

builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

var embeddingModel = builder.Configuration["Rag:EmbeddingModel"] ?? "embeddinggemma";
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
    new OllamaApiClient(new Uri("http://localhost:11434"), embeddingModel));
builder.Services.AddSingleton<DocumentIndex>();
builder.Services.AddKeyedSingleton<IChatClient>("ollama",
    new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2"));

var app = builder.Build();

app.MapMcp("/mcp");

app.MapGrpcService<RecommenderGrpcService>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Laboratorul 3 - Minimal API
app.MapLibraryApi();
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, RecommendationService service, CancellationToken ct) =>
    {
        var recommendations = await service.RecommendAsync(id, top ?? 5, ct);
        return TypedResults.Ok(recommendations
            .Select(r => new RecommendationDto(r.BookId, r.Title, r.Score, r.Fallback))
            .ToList());
    })
.WithTags("Recomandări");
// Laboratorul 3 - Recomandari generate de AI
app.MapPost("/api/v2/books/{id:int}/pitch",
    async (int id, LibraryContext db, IChatClient ai) =>
    {
        var b = await db.Book
            .Include(x => x.Author)
            .Include(x => x.Genre)
            .FirstOrDefaultAsync(x => x.ID == id);

        if (b is null)
            return Results.NotFound();

        List<ChatMessage> messages =
        [
            new(ChatRole.System,
                "Ești bibliotecar. Răspunde în română, în cel mult 2 propoziții."),

            new(ChatRole.User,
                $"Recomandă „{b.Title}” de {b.Author?.FullName} " +
                $"({b.Genre?.Name}). Descriere: {b.Description}")
        ];

        ChatResponse r = await ai.GetResponseAsync(messages);

        return Results.Ok(new
        {
            b.Title,
            Pitch = r.Text
        });
    });

// Laboratorul 3 - Intrebari adresate modelului AI
app.MapGet("/api/v2/ask",
    async (string q, IChatClient ai) =>
        (await ai.GetResponseAsync(q)).Text);

// Initializarea bazei de date
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<LibraryContext>();

    db.Database.Migrate();
    LibrarySeed.Seed(db);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "start",
    pattern: "start",
    defaults: new { controller = "Home", action = "Index" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    var index = app.Services.GetRequiredService<DocumentIndex>();
    await index.BuildAsync(db, Path.Combine(app.Environment.ContentRootPath, "Docs", "regulament.md"),
        app.Configuration["Rag:ChunkMode"] ?? "sectiuni");
}

app.Run();