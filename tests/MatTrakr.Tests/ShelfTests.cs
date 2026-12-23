using System.Net;
using MatTrakr.Data;
using MatTrakr.Services;
using MatTrakr.ViewComponents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatTrakr.Tests;

/// <summary>What the pages read: the start page, one page of a list, the counts; and that the pages show it.</summary>
public sealed class ShelfTests(TrakrFactory site) : IClassFixture<TrakrFactory>
{
    private async Task<T> InAppAsync<T>(Func<AppDbContext, ShelfService, Task<T>> work)
    {
        using var scope = site.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<ShelfService>());
    }

    private Task<User> NewUserAsync() => InAppAsync(async (db, _) =>
    {
        var user = new User { Username = Guid.NewGuid().ToString("N"), DisplayName = "Test" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    });

    private Task<TrackList> NewListAsync(long owner, MediaType type, params ListItem[] items) => InAppAsync(async (db, _) =>
    {
        var list = new TrackList { Name = "Liste " + Guid.NewGuid().ToString("N")[..6], Type = type, OwnerUserId = owner, IsFavorite = true };
        foreach (var item in items) list.Items.Add(item);
        db.Lists.Add(list);
        await db.SaveChangesAsync();
        return list;
    });

    private static ListItem Series(string title, int total, params int[] watched)
    {
        var item = new ListItem { Title = title, TotalSeasons = total };
        item.SetWatchedSeasons(watched, total);
        return item;
    }

    [Fact]
    public async Task The_row_starts_with_what_is_in_progress_and_leaves_out_read_only_lists()
    {
        var me = await NewUserAsync();
        var other = await NewUserAsync();
        await NewListAsync(me.Id, MediaType.Series, Series("Angefangen", 3, 1), Series("Offen", 2), Series("Fertig", 1, 1));
        var foreign = await NewListAsync(other.Id, MediaType.Series, Series("Fremd", 4, 1, 2));
        await InAppAsync(async (db, _) =>
        {
            db.ListShares.Add(new ListShare { ListId = foreign.Id, SharedWithUserId = me.Id, Permission = SharePermission.ReadOnly });
            return await db.SaveChangesAsync();
        });

        var home = await InAppAsync((_, shelf) => shelf.GetHomeAsync(me.Id));

        Assert.Equal(["Angefangen", "Offen"], home.UpNext.Select(i => i.Item.Title));
        Assert.Equal(2, home.UpNext[0].Item.NextSeason);
        Assert.Equal(2, home.Lists.Count); // the shared list is shown, its numbers are not mine
        Assert.Equal(new StatusCounts(1, 1, 1, 0), home.Totals);
        Assert.Null(home.MyAverageStars);
    }

    [Fact]
    public async Task The_counts_of_the_tabs_follow_the_search_and_a_page_too_far_shows_the_last_one()
    {
        var me = await NewUserAsync();
        var items = Enumerable.Range(1, 30).Select(n => new ListItem { Title = $"Band {n:00}", Status = n <= 10 ? ItemStatus.Done : ItemStatus.Open })
            .Append(new ListItem { Title = "Anders", Status = ItemStatus.Abandoned }).ToArray();
        var list = await NewListAsync(me.Id, MediaType.Books, items);

        var page = await InAppAsync((_, shelf) => shelf.GetItemsAsync(list.Id, "Band", "open", null, 99));

        Assert.Equal(20, page.TotalCount);
        Assert.Equal(1, page.Page);
        Assert.Equal(new StatusCounts(20, 0, 10, 0), page.Counts);
        Assert.Equal(31, page.ListCounts.Total);
        Assert.Equal(32, page.ListCounts.DonePercent);

        var last = await InAppAsync((_, shelf) => shelf.GetItemsAsync(list.Id, null, null, "title_desc", 99));
        Assert.Equal(2, last.Page);
        Assert.Equal("Anders", last.Items[^1].Title);
    }

    [Fact]
    public void A_filter_tab_keeps_search_and_sorting_and_drops_the_page_number()
    {
        var model = new ListPageModel
        {
            List = new TrackList { Type = MediaType.Movies },
            Page = new ItemPage([], new StatusCounts(1, 0, 2, 0), new StatusCounts(3, 0, 2, 1), 0, 1),
            Q = "a&b",
            Sort = "year",
        };

        Assert.Equal("?q=a%26b&sort=year&status=done", model.Url("done"));
        // no "Teilweise" for films, "Abgebrochen" because the list has one
        Assert.Equal(["", "open", "done", "abandoned"], model.Tabs().Tabs.Select(t => t.Key));
        Assert.Equal([3, 1, 2, 0], model.Tabs().Tabs.Select(t => t.Badge));
    }

    [Fact]
    public void A_title_always_gets_the_same_tint()
    {
        // Fixed numbers: tint() in add.js gives the same ones for these titles.
        Assert.Equal(7, Ui.Tint("Die Kartografen"));
        Assert.Equal(9, Ui.Tint("Bücher für später"));
        Assert.InRange(Ui.Tint(null), 0, Ui.TintCount - 1);
    }

    [Fact]
    public async Task The_pages_show_the_first_run_then_the_list_with_status_and_the_public_link()
    {
        var browser = site.Browser();
        await LocalForm.SignInAsync(browser, "/Account/Login");
        var admin = await InAppAsync(async (db, _) =>
        {
            var user = await db.Users.FirstAsync(u => u.Username == "admin");
            user.MustChangePassword = false;
            await db.SaveChangesAsync();
            return user;
        });
        Assert.Contains("Was möchtest du dir merken?", await TextAsync(browser, "/"));

        var list = await NewListAsync(admin.Id, MediaType.Series, Series("Die Kartografen", 3, 1, 2));
        await InAppAsync(async (db, _) =>
        {
            db.ListShares.Add(new ListShare { ListId = list.Id, Token = "test-link" });
            return await db.SaveChangesAsync();
        });

        Assert.Contains("Weiterschauen", await TextAsync(browser, "/"));

        var page = await TextAsync(browser, $"/Lists/{list.Id}");
        Assert.Contains("mt-mark--partial", page);
        Assert.Contains("2/3", page);
        Assert.DoesNotContain("mt-tile--bottom", page);

        // The personal setting "Unten" puts the mark on the bottom edge.
        await InAppAsync((db, _) => db.Users.Where(u => u.Id == admin.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.CardStatusPosition, CardStatusPosition.Below)));
        Assert.Contains("mt-tile--bottom", await TextAsync(browser, $"/Lists/{list.Id}"));

        var shared = await TextAsync(site.Browser(), "/Shared/test-link");
        Assert.Contains("Die Kartografen", shared);
        Assert.DoesNotContain($"/Lists/{list.Id}/Items/", shared);
        Assert.Equal(HttpStatusCode.NotFound, (await site.Browser().GetAsync("/Shared/weg")).StatusCode);
    }

    private static async Task<string> TextAsync(HttpClient browser, string path)
    {
        var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }
}
