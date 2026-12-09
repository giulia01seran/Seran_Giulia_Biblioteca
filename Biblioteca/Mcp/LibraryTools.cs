// Mcp/LibraryTools.cs
using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;

public record BookInfo(int Id, string Title, string? Author, string? Genre, int Year, decimal Price);

public record BookDetails(int Id, string Title, string? Author, string? Genre, int Year,
                          decimal Price, string? Description, int Orders);

[McpServerToolType]
public class LibraryTools
{
    [McpServerTool(Name = "search_books", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Caută în catalog după un termen din titlu sau din numele autorului, de exemplu «Aveți Enigma Otiliei?». Întoarce cel mult 10 potriviri cu ID, titlu, autor, gen, an și preț.")]
    public static async Task<List<BookInfo>> SearchBooks(
        LibraryContext db,                                    
        [Description("Cuvantul cautat, de exemplu 'Rebreanu' sau 'Ion'.")] string query,
        CancellationToken ct)
    {
        var q = query.Trim();
        return await db.Book.AsNoTracking()
            .Where(b => b.Title.Contains(q)
                     || (b.Author != null && (b.Author.LastName.Contains(q) || b.Author.FirstName.Contains(q))))
            .OrderBy(b => b.Title)
            .Take(10)
            .Select(b => new BookInfo(b.ID, b.Title,
                b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
                b.Genre == null ? null : b.Genre.Name,
                b.Year, b.Price))
            .ToListAsync(ct);
    }

    [McpServerTool(Name = "get_book_details", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Arată detaliile unei cărți când ai ID-ul ei, de exemplu «Cât costă cartea cu ID 14?». Întoarce autorul, genul, anul, prețul, descrierea și numărul de comenzi. Dacă ai doar titlul, caută întâi cartea cu search_books.")]
    public static async Task<BookDetails?> GetBookDetails(
        LibraryContext db,
        [Description("ID-ul cartii din catalog.")] int bookId,
        CancellationToken ct)
    {
        return await db.Book.AsNoTracking()
            .Where(b => b.ID == bookId)
            .Select(b => new BookDetails(b.ID, b.Title,
                b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
                b.Genre == null ? null : b.Genre.Name,
                b.Year, b.Price, b.Description, b.Orders.Count()))
            .FirstOrDefaultAsync(ct);
    }

    [McpServerTool(Name = "recommend_books", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Oferă recomandări personalizate pentru un cititor identificat prin readerId, de exemplu «Ce să citesc mai departe? Sunt cititorul 57». Pentru un cititor fără evaluări întoarce lista de rezervă.")]
    public static async Task<List<RecommendationResult>> RecommendBooks(
        RecommendationService recs,                           // serviciul din I6
        [Description("ID-ul cititorului (ReaderId).")] int readerId,
        [Description("Câte recomandări (1–10). Implicit 5.")] int top = 5,
        CancellationToken ct = default)
    {
        return await recs.RecommendAsync(readerId, Math.Clamp(top, 1, 10), ct);
    }

    // ---------- Misiunea 3 · tool-ul nou  ----------
    [McpServerTool(Name = "top_books_by_price", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Afișează cele mai scumpe sau cele mai ieftine cărți din întregul catalog, de exemplu «Arată două cărți ieftine» (mostExpensive=false, top=2).")]
    public static async Task<List<BookInfo>> TopBooksByPrice(
        LibraryContext db,
        [Description("true = cele mai scumpe; false = cele mai ieftine.")] bool mostExpensive,
        [Description("Câte cărți (1–10). Implicit 3.")] int top = 3,
        CancellationToken ct = default)
    {
        var books = db.Book.AsNoTracking();
        books = mostExpensive ? books.OrderByDescending(b => b.Price).ThenBy(b => b.ID) : books.OrderBy(b => b.Price).ThenBy(b => b.ID);
        return await books.Take(Math.Clamp(top, 1, 10))
            .Select(b => new BookInfo(b.ID, b.Title,
                b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
                b.Genre == null ? null : b.Genre.Name, b.Year, b.Price))
            .ToListAsync(ct);
    }

    [McpServerTool(Name = "books_by_author", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Listează până la 10 cărți pentru un nume de autor, de exemplu «Listează cărțile autorului Mihail Sadoveanu», cu ID, titlu, autor, gen, an și preț.")]
    public static async Task<List<BookInfo>> BooksByAuthor(
        LibraryContext db,
        [Description("Numele autorului, de exemplu «Liviu Rebreanu» sau «Rebreanu».")] string authorName,
        CancellationToken ct)
    {
        var name = authorName.Trim();
        if (name.Length == 0) return [];

        return await db.Book.AsNoTracking()
            .Where(b => b.Author != null &&
                (b.Author.FirstName + " " + b.Author.LastName).Contains(name))
            .OrderBy(b => b.Title)
            .ThenBy(b => b.ID)
            .Take(10)
            .Select(b => new BookInfo(b.ID, b.Title,
                b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
                b.Genre == null ? null : b.Genre.Name, b.Year, b.Price))
            .ToListAsync(ct);
    }

    [McpServerTool(Name = "books_by_year", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Caută în catalog cărțile publicate într-un an exact, de exemplu «Ce cărți aveți din 1933?» (year=1933). Întoarce până la 10 titluri cu datele din catalog.")]
    public static async Task<List<BookInfo>> BooksByYear(
        LibraryContext db,
        [Description("Anul exact al publicării.")] int year,
        CancellationToken ct)
    {
        return await db.Book.AsNoTracking()
            .Where(b => b.Year == year)
            .OrderBy(b => b.Title)
            .ThenBy(b => b.ID)
            .Take(10)
            .Select(b => new BookInfo(b.ID, b.Title,
                b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
                b.Genre == null ? null : b.Genre.Name,
                b.Year, b.Price))
            .ToListAsync(ct);
    }
}
