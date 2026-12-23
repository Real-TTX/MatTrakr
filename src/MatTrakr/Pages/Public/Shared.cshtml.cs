using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using MatTrakr.Data;
using MatTrakr.Services;
using MatTrakr.ViewComponents;

namespace MatTrakr.Pages.Public;

/// <summary>Anonymous read-only view of a list shared via public token link.</summary>
public class SharedModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly ShelfService _shelf;

    public SharedModel(AppDbContext db, ShelfService shelf)
    {
        _db = db;
        _shelf = shelf;
    }

    /// <summary>Null when the link is unknown or was revoked.</summary>
    public ListPageModel? Body { get; private set; }

    public async Task<IActionResult> OnGetAsync(string token, string? q, string? status, string? sort, int p = 1)
    {
        var list = await _db.ListShares.AsNoTracking()
            .Where(s => s.Token == token)
            .Select(s => s.List)
            .FirstOrDefaultAsync();

        if (list is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return Page();
        }

        sort = string.IsNullOrEmpty(sort) ? "title" : sort;
        Body = new ListPageModel
        {
            List = list,
            Page = await _shelf.GetItemsAsync(list.Id, q, status, sort, p),
            Q = q,
            Status = status,
            Sort = sort,
            // The page looks the way its owner has set it up.
            Position = await _db.Users.Where(u => u.Id == list.OwnerUserId).Select(u => u.CardStatusPosition).FirstOrDefaultAsync(),
        };
        return Page();
    }
}
