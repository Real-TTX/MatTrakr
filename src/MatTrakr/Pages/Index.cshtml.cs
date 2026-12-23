using Microsoft.AspNetCore.Mvc.RazorPages;
using MatTrakr.Data;
using MatTrakr.Services;

namespace MatTrakr.Pages;

/// <summary>The start page: what comes next, the key numbers and all lists.</summary>
public class IndexModel : PageModel
{
    private readonly ShelfService _shelf;
    private readonly ICurrentUser _currentUser;

    public IndexModel(ShelfService shelf, ICurrentUser currentUser)
    {
        _shelf = shelf;
        _currentUser = currentUser;
    }

    public HomeShelf Home { get; private set; } = new([], [], StatusCounts.Empty, null, 0);

    /// <summary>
    /// Nothing has been added yet: the page explains how to start instead of showing zeros. Like the numbers, it only looks
    /// at lists the user may edit; what others share read-only does not count.
    /// </summary>
    public bool IsFirstRun => Home.Totals.Total == 0;

    /// <summary>The first own list of each type, for the three ways to start.</summary>
    public IEnumerable<TrackList> StartLists => Home.Lists
        .Where(l => l.Access == ListAccess.Owner)
        .GroupBy(l => l.List.Type)
        .Select(g => g.First().List)
        .OrderBy(l => l.Type);

    /// <summary>"Weiterschauen", "Weiterlesen" or, when nothing has been started, "Als Nächstes".</summary>
    public string UpNextTitle
    {
        get
        {
            if (Home.UpNext.All(i => i.Item.Status == ItemStatus.Open)) return "Als Nächstes";
            var books = Home.UpNext.Any(i => i.Type == MediaType.Books);
            var films = Home.UpNext.Any(i => i.Type != MediaType.Books);
            return books && films ? "Weiterschauen & weiterlesen" : books ? "Weiterlesen" : "Weiterschauen";
        }
    }

    public async Task OnGetAsync()
    {
        if (_currentUser.UserId is { } userId) Home = await _shelf.GetHomeAsync(userId);
    }
}
