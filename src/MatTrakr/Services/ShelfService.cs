using Microsoft.EntityFrameworkCore;
using MatTrakr.Data;

namespace MatTrakr.Services;

/// <summary>How many entries of a list (or of several lists) stand at each status.</summary>
public sealed record StatusCounts(int Open, int Partial, int Done, int Abandoned)
{
    public static readonly StatusCounts Empty = new(0, 0, 0, 0);

    public int Total => Open + Partial + Done + Abandoned;

    /// <summary>The finished share in whole percent (0 for an empty list, 100 only when every entry is done).</summary>
    public int DonePercent => Total == 0 ? 0 : (int)Math.Floor(Done * 100d / Total);

    public static StatusCounts operator +(StatusCounts a, StatusCounts b) =>
        new(a.Open + b.Open, a.Partial + b.Partial, a.Done + b.Done, a.Abandoned + b.Abandoned);

    /// <summary>The count of one filter key of the list page ("open", "partial", "done", "abandoned"; anything else = all).</summary>
    public int Of(string? key) => key switch
    {
        "open" => Open,
        "partial" => Partial,
        "done" => Done,
        "abandoned" => Abandoned,
        _ => Total,
    };
}

/// <summary>What a picture of an entry needs: the title (for the drawn placeholder) and the address of the cover.</summary>
public sealed record CoverRef(string Title, string? Url);

/// <summary>One list on the start page: its access, its counts and its newest covers.</summary>
public sealed record ShelfList(TrackList List, ListAccess Access, StatusCounts Counts, IReadOnlyList<CoverRef> Covers);

/// <summary>One entry of the row "Weiterschauen": a series in progress or an entry that is still open.</summary>
public sealed record UpNextItem(ListItem Item, MediaType Type, string ListName);

/// <summary>The start page of one user.</summary>
public sealed record HomeShelf(
    IReadOnlyList<ShelfList> Lists,
    IReadOnlyList<UpNextItem> UpNext,
    StatusCounts Totals,
    double? MyAverageStars,
    int MyRatingCount);

/// <summary>One page of a list. <see cref="Counts"/> follow the search but not the status, so the filter tabs can show them.</summary>
public sealed record ItemPage(IReadOnlyList<ListItem> Items, StatusCounts Counts, StatusCounts ListCounts, int TotalCount, int Page);

/// <summary>
/// Reads the lists for the pages: the start page, one page of a list, and the counts of the menu. Every method needs a fixed
/// number of queries, however many lists or entries there are. Who may see a list is decided by <see cref="ListAccessService"/>.
/// </summary>
public class ShelfService
{
    public const int PageSize = 24;
    private const int UpNextCount = 12;
    private const int CoversPerList = 3;

    private readonly AppDbContext _db;
    private readonly ListAccessService _access;

    public ShelfService(AppDbContext db, ListAccessService access)
    {
        _db = db;
        _access = access;
    }

    /// <summary>The counts of the given lists; a list without entries is missing in the result.</summary>
    public async Task<Dictionary<long, StatusCounts>> GetCountsAsync(IReadOnlyCollection<long> listIds)
    {
        if (listIds.Count == 0) return new();

        var rows = await _db.ListItems
            .Where(i => listIds.Contains(i.ListId))
            .GroupBy(i => new { i.ListId, i.Status })
            .Select(g => new { g.Key.ListId, g.Key.Status, Count = g.Count() })
            .ToListAsync();

        return rows.GroupBy(r => r.ListId).ToDictionary(
            g => g.Key,
            g => ToCounts(g.Select(r => (r.Status, r.Count))));
    }

    /// <summary>
    /// The start page. The row "next" and the totals only look at lists the user may edit: a list that is shared
    /// read-only shows somebody else's progress.
    /// </summary>
    public async Task<HomeShelf> GetHomeAsync(long userId)
    {
        var visible = await _access.GetVisibleListsAsync(userId);
        var ids = visible.Select(v => v.List.Id).ToList();
        var counts = await GetCountsAsync(ids);
        var covers = await GetNewestCoversAsync(ids);

        var lists = visible
            .Select(v => new ShelfList(v.List, v.Access,
                counts.GetValueOrDefault(v.List.Id, StatusCounts.Empty),
                covers.GetValueOrDefault(v.List.Id, [])))
            .ToList();

        var editable = lists.Where(l => l.Access >= ListAccess.Edit).ToDictionary(l => l.List.Id, l => l.List);
        var editableIds = editable.Keys.ToList();

        // Started entries first (the one touched last in front), then the newest open ones.
        var next = await _db.ListItems.AsNoTracking()
            .Where(i => editableIds.Contains(i.ListId) && (i.Status == ItemStatus.Partial || i.Status == ItemStatus.Open))
            .OrderByDescending(i => i.Status == ItemStatus.Partial)
            .ThenByDescending(i => i.Status == ItemStatus.Partial ? i.UpdateDate : i.CreateDate)
            .ThenByDescending(i => i.Id)
            .Take(UpNextCount)
            .ToListAsync();

        var mine = await _db.ItemRatings
            .Where(r => r.UserId == userId && ids.Contains(r.ListItem!.ListId))
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Average = g.Average(r => (double)r.Stars) })
            .FirstOrDefaultAsync();

        return new HomeShelf(
            lists,
            next.Select(i => new UpNextItem(i, editable[i.ListId].Type, editable[i.ListId].Name)).ToList(),
            lists.Where(l => l.Access >= ListAccess.Edit).Aggregate(StatusCounts.Empty, (sum, l) => sum + l.Counts),
            mine?.Average,
            mine?.Count ?? 0);
    }

    /// <summary>One page of a list, searched, filtered and sorted. A page beyond the last one shows the last one.</summary>
    public async Task<ItemPage> GetItemsAsync(long listId, string? search, string? status, string? sort, int page)
    {
        var inList = _db.ListItems.AsNoTracking().Where(i => i.ListId == listId);
        var listCounts = await CountAsync(inList);

        var query = inList;
        var counts = listCounts;
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(i => EF.Functions.Like(i.Title, $"%{search}%"));
            counts = await CountAsync(query);
        }

        ItemStatus? wanted = status switch
        {
            "open" => ItemStatus.Open,
            "partial" => ItemStatus.Partial,
            "done" => ItemStatus.Done,
            "abandoned" => ItemStatus.Abandoned,
            _ => null,
        };
        if (wanted is { } value) query = query.Where(i => i.Status == value);

        var total = counts.Of(wanted is null ? null : status);
        var last = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, last);

        query = sort switch
        {
            "title_desc" => query.OrderByDescending(i => i.Title).ThenBy(i => i.Id),
            "year" => query.OrderByDescending(i => i.Year).ThenBy(i => i.Title),
            "added" => query.OrderByDescending(i => i.CreateDate).ThenByDescending(i => i.Id),
            _ => query.OrderBy(i => i.Title).ThenBy(i => i.Id),
        };

        var items = await query.Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();
        return new ItemPage(items, counts, listCounts, total, page);
    }

    /// <summary>The user's own stars of the given entries; entries without a rating are missing in the result.</summary>
    public async Task<Dictionary<long, int>> GetMyStarsAsync(long userId, IReadOnlyCollection<long> itemIds) =>
        await _db.ItemRatings.AsNoTracking()
            .Where(r => r.UserId == userId && itemIds.Contains(r.ListItemId))
            .ToDictionaryAsync(r => r.ListItemId, r => r.Stars);

    /// <summary>The newest entries of every list for its small fan of covers; an entry with a picture goes before one without.</summary>
    private async Task<Dictionary<long, IReadOnlyList<CoverRef>>> GetNewestCoversAsync(IReadOnlyCollection<long> listIds)
    {
        if (listIds.Count == 0) return new();

        var rows = await _db.Lists.AsNoTracking()
            .Where(l => listIds.Contains(l.Id))
            .Select(l => new
            {
                l.Id,
                Covers = l.Items
                    .OrderByDescending(i => i.CoverUrl != null && i.CoverUrl != "")
                    .ThenByDescending(i => i.CreateDate)
                    .ThenByDescending(i => i.Id)
                    .Take(CoversPerList)
                    .Select(i => new { i.Title, i.CoverUrl })
                    .ToList(),
            })
            .ToListAsync();

        return rows.ToDictionary(
            r => r.Id,
            r => (IReadOnlyList<CoverRef>)r.Covers.Select(c => new CoverRef(c.Title, c.CoverUrl)).ToList());
    }

    private static async Task<StatusCounts> CountAsync(IQueryable<ListItem> query)
    {
        var rows = await query.GroupBy(i => i.Status).Select(g => new { Status = g.Key, Count = g.Count() }).ToListAsync();
        return ToCounts(rows.Select(r => (r.Status, r.Count)));
    }

    private static StatusCounts ToCounts(IEnumerable<(ItemStatus Status, int Count)> rows)
    {
        var by = rows.ToDictionary(r => r.Status, r => r.Count);
        return new StatusCounts(
            by.GetValueOrDefault(ItemStatus.Open),
            by.GetValueOrDefault(ItemStatus.Partial),
            by.GetValueOrDefault(ItemStatus.Done),
            by.GetValueOrDefault(ItemStatus.Abandoned));
    }
}
