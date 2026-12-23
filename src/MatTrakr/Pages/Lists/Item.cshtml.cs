using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using MatTrakr.Data;
using MatTrakr.Services;

namespace MatTrakr.Pages.Lists;

public class ItemModel : PageModel
{
    private readonly AppDbContext _db;
    private readonly ListAccessService _access;
    private readonly ICurrentUser _currentUser;

    public ItemModel(AppDbContext db, ListAccessService access, ICurrentUser currentUser)
    {
        _db = db;
        _access = access;
        _currentUser = currentUser;
    }

    public TrackList List { get; set; } = null!;
    public ListItem Item { get; set; } = null!;
    public ListAccess Access { get; set; }
    public List<TrackList> MoveTargets { get; set; } = new();

    [BindProperty] public ItemStatus Status { get; set; }
    [BindProperty] public List<int> Seasons { get; set; } = new();
    [BindProperty] public long MoveToListId { get; set; }

    [BindProperty] public int MyStars { get; set; }
    [BindProperty] public string? MyComment { get; set; }

    /// <summary>
    /// The page has two forms, the progress and the rating. When one is sent while the other has unsaved changes, site.js
    /// sends those along and sets the flag of the other form, so that nothing is lost.
    /// </summary>
    [BindProperty] public bool WithProgress { get; set; }
    [BindProperty] public bool WithRating { get; set; }

    public List<RatingView> Ratings { get; set; } = new();
    public record RatingView(string Name, int Stars, string? Comment, bool IsMine);

    public bool CanEdit => Access >= ListAccess.Edit;
    public string DoneWord => List.Type == MediaType.Books ? "Gelesen" : "Gesehen";
    public string OpenWord => List.Type == MediaType.Books ? "Ungelesen" : "Ungesehen";

    /// <summary>The author of a book, or the original title of a film or series; null when it is not known.</summary>
    public string? Subtitle
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Item.MetadataJson)) return null;
            try
            {
                using var meta = JsonDocument.Parse(Item.MetadataJson);
                return meta.RootElement.ValueKind == JsonValueKind.Object
                       && meta.RootElement.TryGetProperty("subtitle", out var value)
                       && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
            }
            catch (JsonException)
            {
                return null; // the extras are optional; the page works without them
            }
        }
    }

    /// <summary>The average of everybody's stars; null without a rating.</summary>
    public double? AverageStars => Ratings.Count == 0 ? null : Ratings.Average(r => r.Stars);

    /// <summary>Series with a known season count → track watched seasons (auto status).</summary>
    public bool UsesSeasons => List.Type == MediaType.Series && Item.TotalSeasons is > 0;

    /// <summary>Where the entry comes from, in words. Books of Open Library are stored as "Google Books"; their id tells them apart.</summary>
    public string SourceName => Item.Source switch
    {
        ExternalSource.Tmdb => "TMDb",
        ExternalSource.GoogleBooks => Item.ExternalId?.StartsWith("/works/", StringComparison.Ordinal) == true ? "Open Library" : "Google Books",
        _ => "Eigener Eintrag",
    };

    /// <summary>The name of the owner when the list belongs to somebody else.</summary>
    public string? OwnerName => Access == ListAccess.Owner ? null : List.Owner?.DisplayName;

    public string? Error { get; set; }
    public string? RatingError { get; set; }

    public async Task<IActionResult> OnGetAsync(long listId, long itemId)
    {
        var result = await LoadAsync(listId, itemId, ListAccess.ReadOnly);
        if (result is not null) return result;

        Status = Item.Status;
        Seasons = Item.WatchedSeasonNumbers.OrderBy(n => n).ToList();
        await LoadRatingsAsync(_currentUser.UserId!.Value, itemId);
        return Page();
    }

    /// <summary>Set/update/clear the current user's personal rating (ReadOnly access is enough).</summary>
    public async Task<IActionResult> OnPostRateAsync(long listId, long itemId)
    {
        var result = await LoadAsync(listId, itemId, ListAccess.ReadOnly);
        if (result is not null) return result;

        WithRating = true;
        WithProgress = WithProgress && CanEdit;
        if (MyStars < 1 && string.IsNullOrWhiteSpace(MyComment) && !await _db.ItemRatings.AnyAsync(r => r.ListItemId == itemId && r.UserId == _currentUser.UserId))
        {
            RatingError = "Wähl zuerst Sterne.";
            return await ShowAgainAsync();
        }
        return await SaveAsync() ?? Redirect($"/Lists/{Item.ListId}/Items/{itemId}");
    }

    private async Task LoadRatingsAsync(long userId, long itemId)
    {
        var ratings = await _db.ItemRatings.AsNoTracking()
            .Where(r => r.ListItemId == itemId)
            .Include(r => r.User)
            .OrderByDescending(r => r.Stars)
            .ToListAsync();

        Ratings = ratings.Select(r => new RatingView(
            string.IsNullOrWhiteSpace(r.User?.DisplayName) ? (r.User?.Username ?? "?") : r.User!.DisplayName,
            r.Stars, r.Comment, r.UserId == userId)).ToList();

        var mine = ratings.FirstOrDefault(r => r.UserId == userId);
        MyStars = mine?.Stars ?? 0;
        MyComment = mine?.Comment;
    }

    /// <summary>Set the status and the seasons, and move the entry when another list is chosen.</summary>
    public async Task<IActionResult> OnPostAsync(long listId, long itemId)
    {
        var result = await LoadAsync(listId, itemId, ListAccess.Edit);
        if (result is not null) return result;

        WithProgress = true;
        return await SaveAsync() ?? Redirect($"/Lists/{Item.ListId}");
    }

    /// <summary>Saves the parts that were sent, all or none: the page with a message when one of them is not valid, otherwise null.</summary>
    private async Task<IActionResult?> SaveAsync()
    {
        string? flash = null;
        if (WithRating)
        {
            var (message, error) = await ApplyRatingAsync(_currentUser.UserId!.Value);
            if (error is not null)
            {
                RatingError = error;
                return await ShowAgainAsync();
            }
            flash = message;
        }
        if (WithProgress)
        {
            var (message, error) = await ApplyProgressAsync();
            if (error is not null)
            {
                Error = error;
                return await ShowAgainAsync();
            }
            flash = message; // says more than the one of the rating
        }

        await _db.SaveChangesAsync();
        TempData["Flash"] = flash;
        return null;
    }

    private async Task<(string? Message, string? Error)> ApplyRatingAsync(long userId)
    {
        var stars = Math.Clamp(MyStars, 0, 5);
        var comment = string.IsNullOrWhiteSpace(MyComment) ? null : MyComment.Trim();
        if (comment is { Length: > 1000 }) comment = comment[..1000];

        var existing = await _db.ItemRatings
            .FirstOrDefaultAsync(r => r.ListItemId == Item.Id && r.UserId == userId);

        if (stars == 0)
        {
            // A note needs stars: it is not thrown away without a word, neither a new one nor the one that is stored.
            if (comment is not null)
            {
                return (null, existing is null ? "Wähl noch Sterne dazu." : "Wähl noch Sterne dazu. Zum Entfernen der Bewertung leere auch die Notiz.");
            }
            if (existing is null) return (null, null); // sent along with the progress, but empty
            _db.ItemRatings.Remove(existing);
            return ("Bewertung entfernt.", null);
        }

        if (existing is null)
        {
            existing = new ItemRating { ListItemId = Item.Id, UserId = userId };
            _db.ItemRatings.Add(existing);
        }
        existing.Stars = stars;
        existing.Comment = comment;
        return ("Bewertung gespeichert.", null);
    }

    private async Task<(string? Message, string? Error)> ApplyProgressAsync()
    {
        // Status comes from the shortcuts (incl. Abgebrochen). For series we also
        // persist which seasons are watched; the two are kept in sync client-side.
        if (UsesSeasons)
        {
            var total = Item.TotalSeasons!.Value;
            var set = Seasons.Where(s => s >= 1 && s <= total).Distinct().OrderBy(s => s).ToList();
            Item.WatchedSeasonsData = set.Count == 0 ? null : string.Join(",", set);
            Item.WatchedSeasons = set.Count;
        }
        Item.Status = Status;

        // Optional move — target must be editable and of the same media type.
        if (MoveToListId == 0 || MoveToListId == Item.ListId) return ("Gespeichert.", null);

        var target = MoveTargets.FirstOrDefault(t => t.Id == MoveToListId);
        if (target is null) return (null, "In diese Liste kann der Eintrag nicht verschoben werden.");

        var duplicate = await _db.ListItems.AnyAsync(i =>
            i.ListId == target.Id && i.ExternalId == Item.ExternalId && i.ExternalId != null);
        if (duplicate) return (null, $"„{Item.Title}“ steht schon in „{target.Name}“.");

        Item.ListId = target.Id;
        return ($"Nach „{target.Name}“ verschoben.", null);
    }

    public async Task<IActionResult> OnPostDeleteAsync(long listId, long itemId)
    {
        var result = await LoadAsync(listId, itemId, ListAccess.Edit);
        if (result is not null) return result;

        _db.ListItems.Remove(Item);
        await _db.SaveChangesAsync();
        TempData["Flash"] = $"„{Item.Title}“ gelöscht.";
        return Redirect($"/Lists/{listId}");
    }

    /// <summary>The page again with a message; nothing was saved, and what was sent stays in the forms.</summary>
    private async Task<IActionResult> ShowAgainAsync()
    {
        var (stars, comment) = (MyStars, MyComment);
        await LoadRatingsAsync(_currentUser.UserId!.Value, Item.Id);
        if (WithRating) (MyStars, MyComment) = (stars, comment);

        if (!WithProgress) (Status, Seasons) = (Item.Status, Item.WatchedSeasonNumbers.OrderBy(n => n).ToList());
        return Page();
    }

    private async Task<IActionResult?> LoadAsync(long listId, long itemId, ListAccess required)
    {
        var userId = _currentUser.UserId;
        if (userId is null) return Redirect("/Account/Login");

        Access = await _access.GetAccessAsync(userId.Value, listId);
        if (Access < required) return Redirect("/Account/AccessDenied");

        List = (await _db.Lists.AsNoTracking().Include(l => l.Owner).FirstOrDefaultAsync(l => l.Id == listId))!;

        var item = await _db.ListItems.FirstOrDefaultAsync(i => i.Id == itemId && i.ListId == listId);
        if (item is null) return Redirect($"/Lists/{listId}");
        Item = item;

        if (Access >= ListAccess.Edit)
            MoveTargets = await _access.GetMoveTargetsAsync(userId.Value, List);

        return null;
    }
}
