using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;
using Microsoft.Extensions.ML;
namespace Biblioteca.Controllers
{
    public class BooksController : Controller
    {
        public record SuggestGenreRequest(string Description);

        [HttpPost]
        public IActionResult SuggestGenre(
            [FromBody] SuggestGenreRequest req,
            [FromServices] PredictionEnginePool<BookText, GenrePrediction> pool)
        {
            if (string.IsNullOrWhiteSpace(req.Description))
                return BadRequest("Descrierea este goală.");

            var prediction = pool.Predict(
                "GenreClassifier",
                new BookText { Description = req.Description });

            return Json(new
            {
                genre = prediction.Genre,
                confidence = prediction.Score.Max()
            });
        }
        private readonly LibraryContext _context;

        private readonly DocumentIndex _index;
        private readonly ILogger<BooksController> _logger;

        public BooksController(LibraryContext context, DocumentIndex index, ILogger<BooksController> logger)
        {
            _context = context;
            _index = index;
            _logger = logger;
        }

        // GET: Books
        public async Task<IActionResult> Index(string? sortOrder, string? currentFilter, string? searchString, int? pageNumber, decimal? minPrice, decimal? maxPrice)
        {
            if (searchString != null) pageNumber = 1;
            else searchString = currentFilter;
            ViewData["CurrentSort"] = sortOrder;
            ViewData["TitleSortParm"] = sortOrder == "title" ? "title_desc" : "title";
            ViewData["AuthorSortParm"] = sortOrder == "author" ? "author_desc" : "author";
            ViewData["PriceSortParm"] = sortOrder == "price" ? "price_desc" : "price";
            ViewData["CurrentFilter"] = searchString;
            ViewData["MinPrice"] = minPrice?.ToString(System.Globalization.CultureInfo.InvariantCulture);
            ViewData["MaxPrice"] = maxPrice?.ToString(System.Globalization.CultureInfo.InvariantCulture);

            var books = _context.Book.AsNoTracking();

            if (!string.IsNullOrEmpty(searchString))
                books = books.Where(b => b.Title.Contains(searchString));

            if (minPrice.HasValue)
                books = books.Where(b => b.Price >= minPrice.Value);
            if (maxPrice.HasValue)
                books = books.Where(b => b.Price <= maxPrice.Value);

            books = sortOrder switch
            {
                "title"      => books.OrderBy(b => b.Title).ThenBy(b => b.ID),
                "title_desc" => books.OrderByDescending(b => b.Title).ThenBy(b => b.ID),
                "price"      => books.OrderBy(b => b.Price).ThenBy(b => b.ID),
                "price_desc" => books.OrderByDescending(b => b.Price).ThenBy(b => b.ID),
                "author" => books.OrderBy(b => b.Author!.LastName).ThenBy(b => b.Author!.FirstName).ThenBy(b => b.ID),
                "author_desc" => books.OrderByDescending(b => b.Author!.LastName).ThenByDescending(b => b.Author!.FirstName).ThenBy(b => b.ID),
                _            => books.OrderByDescending(b => b.Orders.Count).ThenBy(b => b.ID)
            };

            var rows = books
                .Select(b => new BookListItem(b.ID, b.Title,
                    b.Author != null ? b.Author.FirstName + " " + b.Author.LastName : "",
                    b.Genre != null ? b.Genre.Name : "",
                    b.Price, b.Orders.Count));

            return View(await PaginatedList<BookListItem>.CreateAsync(rows, Math.Max(1, pageNumber ?? 1), 8));
        }

        // GET: Books/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book
                .Include(b => b.Author)
                .Include(b => b.Genre)
                .Include(b => b.Orders).ThenInclude(o => o.Customer)
                .AsNoTracking()
                .FirstOrDefaultAsync(b => b.ID == id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // GET: Books/Create
        public IActionResult Create()
        {
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName).ToList(), "ID", "FullName");
            ViewData["GenreID"] = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name");
            return View();
        }

        // POST: Books/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("ID,Title,Year,Price,Description,AuthorID,GenreID")] Book book)
        {
            if (ModelState.IsValid)
            {
                _context.Add(book);
                await _context.SaveChangesAsync();
                await UpdateSearchIndexAsync(book.ID);
                return RedirectToAction(nameof(Index));
            }
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName).ToList(), "ID", "FullName", book.AuthorID);
            ViewData["GenreID"] = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name", book.GenreID);
            return View(book);
        }

        public async Task<IActionResult> Edit(int? id)
        {
            var book = await _context.Book.FindAsync(id);
            if (book is null)
                return NotFound();

            PopulateEditLists(book.AuthorID, book.GenreID);
            return View(new BookEditViewModel
            {
                ID = book.ID,
                Title = book.Title,
                Year = book.Year,
                Price = book.Price,
                Description = book.Description,
                AuthorID = book.AuthorID,
                GenreID = book.GenreID
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, BookEditViewModel vm)
        {
            if (id != vm.ID)
                return NotFound();

            var book = await _context.Book.FindAsync(id);
            if (book is null)
                return NotFound();

            if (!ModelState.IsValid)
            {
                PopulateEditLists(vm.AuthorID, vm.GenreID);
                return View(vm);
            }

            book.Title = vm.Title;
            book.Year = vm.Year;
            book.Price = vm.Price;
            book.Description = vm.Description;
            book.AuthorID = vm.AuthorID;
            book.GenreID = vm.GenreID;
            try
            {
                await _context.SaveChangesAsync();
                await UpdateSearchIndexAsync(book.ID);
            }
            catch (DbUpdateConcurrencyException) when (!BookExists(id))
            {
                return NotFound();
            }
            return RedirectToAction(nameof(Index));
        }

        private void PopulateEditLists(int? authorId, int? genreId)
        {
            ViewData["AuthorID"] = new SelectList(_context.Author.OrderBy(a => a.LastName).ToList(), "ID", "FullName", authorId);
            ViewData["GenreID"] = new SelectList(_context.Genre.OrderBy(g => g.Name), "ID", "Name", genreId);
        }

        // GET: Books/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var book = await _context.Book
                .Include(b => b.Author)
                .Include(b => b.Genre)
                .FirstOrDefaultAsync(m => m.ID == id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // POST: Books/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var book = await _context.Book.FindAsync(id);
            if (book != null)
            {
                _context.Book.Remove(book);
            }

            await _context.SaveChangesAsync();
            await _index.RemoveBookAsync(id);
            return RedirectToAction(nameof(Index));
        }

        private async Task UpdateSearchIndexAsync(int bookId)
        {
            try
            {
                await _index.IndexBookAsync(_context, bookId);
            }
            catch (Exception ex) when (ex is HttpRequestException)
            {
                _logger.LogWarning(ex, "Cartea {BookId} a fost salvată, dar indexarea a eșuat.", bookId);
                TempData["IndexWarning"] = "Cartea a fost salvată. Căutarea semantică se poate actualiza după repornirea Ollama și o nouă salvare.";
            }
        }

        private bool BookExists(int id)
        {
            return _context.Book.Any(e => e.ID == id);
        }
    }
}

