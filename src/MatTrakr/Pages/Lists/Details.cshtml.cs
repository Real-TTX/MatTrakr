using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using MatTrakr.Data;
using MatTrakr.Services;
using MatTrakr.ViewComponents;

namespace MatTrakr.Pages.Lists;

public class DetailsModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly ListAccessService _access;
    private readonly ShelfService _shelf;
    private readonly ICurrentUser _currentUser;

    public DetailsModel(AppDbContext db, ListAccessService access, ShelfService shelf, ICurrentUser currentUser)
    {
        _db = db;
        _access = access;
        _shelf = shelf;
        _currentUser = currentUser;
    }

    public TrackList List { get; private set; } = null!;
    public ListAccess Access { get; private set; }
    public ListPageModel Body { get; private set; } = null!;

    /// <summary>The name of the owner, only for a list of somebody else.</summary>
    public string? OwnerName { get; private set; }

    public bool CanEdit => Access >= ListAccess.Edit;

    public async Task<IActionResult> OnGetAsync(long id, string? q, string? status, string? sort, int p = 1)
    {
        var userId = _currentUser.UserId;
        if (userId is null) return Redirect("/Account/Login");

        Access = await _access.GetAccessAsync(userId.Value, id);
        if (Access == ListAccess.None) return Redirect("/Account/AccessDenied");

        List = await _db.Lists.AsNoTracking().Include(l => l.Owner).FirstAsync(l => l.Id == id);
        OwnerName = Access == ListAccess.Owner ? null : List.Owner?.DisplayName;

        sort = string.IsNullOrEmpty(sort) ? "title" : sort;
        var page = await _shelf.GetItemsAsync(id, q, status, sort, p);
        Body = new ListPageModel
        {
            List = List,
            Page = page,
            Q = q,
            Status = status,
            Sort = sort,
            Position = await _db.Users.Where(u => u.Id == userId.Value).Select(u => u.CardStatusPosition).FirstOrDefaultAsync(),
            MyStars = await _shelf.GetMyStarsAsync(userId.Value, page.Items.Select(i => i.Id).ToList()),
            Linked = true,
        };
        return Page();
    }
}
