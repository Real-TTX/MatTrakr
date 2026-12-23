using MatTrakr.Data;
using MatTrakr.Services;

namespace MatTrakr.ViewComponents;

/// <summary>What the page of a list and the public page of a shared list have in common: filter tabs, sorting, links that keep the state.</summary>
public sealed class ListPageModel
{
    public required TrackList List { get; init; }
    public required ItemPage Page { get; init; }
    public string? Q { get; init; }
    public string? Status { get; init; }
    public string Sort { get; init; } = "title";
    public CardStatusPosition Position { get; init; }
    /// <summary>The own stars per entry (empty on the public page).</summary>
    public IReadOnlyDictionary<long, int> MyStars { get; init; } = new Dictionary<long, int>();
    /// <summary>True when an entry has a page of its own to open.</summary>
    public bool Linked { get; init; }

    /// <summary>The filter tabs with their counts. "Teilweise" only for series; "Abgebrochen" only when there is one (or it is chosen).</summary>
    public TabBarModel Tabs()
    {
        var bar = new TabBarModel { Id = "statusFilter", Label = "Status", ActiveKey = Active };
        Add("", "Alle");
        Add("open", StatusDisplay.OpenWord(List.Type));
        if (List.Type == MediaType.Series || Page.ListCounts.Partial > 0) Add("partial", "Teilweise");
        Add("done", StatusDisplay.DoneWord(List.Type));
        if (Page.ListCounts.Abandoned > 0 || Status == "abandoned") Add("abandoned", "Abgebrochen");
        return bar;

        void Add(string key, string text) =>
            bar.Tabs.Add(new TabItem { Key = key, Text = text, Url = Url(key), Badge = Page.Counts.Of(key) });
    }

    /// <summary>The address of the same page with another status; the search and the sorting stay, the page number does not.</summary>
    public string Url(string? status)
    {
        var query = Query.Where(kv => kv.Key != "status").ToDictionary(kv => kv.Key, kv => kv.Value);
        query["status"] = status;
        var text = string.Join("&", query
            .Where(kv => !string.IsNullOrEmpty(kv.Value))
            .Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value!)}"));
        return text.Length == 0 ? "?" : "?" + text;
    }

    public Dictionary<string, string?> Query => new()
    {
        ["q"] = Q,
        ["status"] = Status,
        ["sort"] = Sort == "title" ? null : Sort,
    };

    public bool IsFiltered => !string.IsNullOrWhiteSpace(Q) || Active.Length > 0;

    private string Active => Status is "open" or "partial" or "done" or "abandoned" ? Status : "";

    public TableToolbarModel Toolbar(bool withSort)
    {
        var bar = new TableToolbarModel
        {
            Id = "itemsToolbar",
            SearchValue = Q,
            SearchPlaceholder = "Titel suchen …",
            SortValue = Sort,
        };
        if (Active.Length > 0) bar.Hidden["status"] = Active;
        if (withSort)
        {
            bar.SortOptions.AddRange(
            [
                new ToolbarSortOption { Value = "title", Text = "Titel A–Z" },
                new ToolbarSortOption { Value = "title_desc", Text = "Titel Z–A" },
                new ToolbarSortOption { Value = "year", Text = "Jahr, neue zuerst" },
                new ToolbarSortOption { Value = "added", Text = "Zuletzt hinzugefügt" },
            ]);
        }
        return bar;
    }
}
