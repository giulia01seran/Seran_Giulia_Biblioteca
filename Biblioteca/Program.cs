using Microsoft.EntityFrameworkCore;
using Biblioteca.Data;
using Biblioteca.Api;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Scalar.AspNetCore;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<LibraryContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("LibraryContext") ?? throw new InvalidOperationException("Connection string 'LibraryContext' not found.")));

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddValidation();
builder.Services.AddOpenApi();
IChatClient chat = new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2");
builder.Services.AddChatClient(chat);

var app = builder.Build();

app.MapLibraryApi();

app.MapPost("/api/v2/books/{id:int}/pitch", async (
    int id, LibraryContext db, IChatClient ai, CancellationToken cancellationToken) =>
{
    var book = await db.Book.Include(b => b.Author).Include(b => b.Genre)
        .FirstOrDefaultAsync(b => b.ID == id, cancellationToken);
    if (book is null) return Results.NotFound();

    List<ChatMessage> messages =
    [
        new(ChatRole.System, "Ești bibliotecar. Răspunde în română, în cel mult 2 propoziții."),
        new(ChatRole.User, $"Recomandă „{book.Title}” de {book.Author?.FullName} " +
                           $"({book.Genre?.Name}). Descriere: {book.Description}")
    ];
    var response = await ai.GetResponseAsync(messages, cancellationToken: cancellationToken);
    return Results.Ok(new { book.Title, Pitch = response.Text });
});

app.MapGet("/api/v2/ask", async (string q, IChatClient ai, CancellationToken cancellationToken) =>
    (await ai.GetResponseAsync(q, cancellationToken: cancellationToken)).Text);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();

    using var scope = app.Services.CreateScope();
    var database = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    database.Database.Migrate();
    using var transaction = database.Database.BeginTransaction();
    LibrarySeed.Seed(database);
    transaction.Commit();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();
app.MapControllerRoute(
    name: "start",
    pattern: "start",
    defaults: new { controller = "Home", action = "Index" })
    .WithStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
