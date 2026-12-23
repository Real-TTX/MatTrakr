using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using MatTrakr.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatTrakr.Tests;

/// <summary>Signs in as the administrator, reads pages and sends forms.</summary>
public abstract class PageTests(TrakrFactory site)
{
    protected async Task<T> DbAsync<T>(Func<AppDbContext, Task<T>> work)
    {
        using var scope = site.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected async Task<(HttpClient Browser, User Admin)> SignInAsync()
    {
        var browser = site.Browser();
        await LocalForm.SignInAsync(browser, "/Account/Login");
        var admin = await DbAsync(async db =>
        {
            var user = await db.Users.FirstAsync(u => u.Username == "admin");
            user.MustChangePassword = false;
            await db.SaveChangesAsync();
            return user;
        });
        return (browser, admin);
    }

    /// <summary>A list with one entry.</summary>
    protected Task<TrackList> NewListAsync(long owner, MediaType type, ListItem item) => DbAsync(async db =>
    {
        var list = new TrackList { Name = "Liste " + Guid.NewGuid().ToString("N")[..6], Type = type, OwnerUserId = owner, IsFavorite = true };
        list.Items.Add(item);
        db.Lists.Add(list);
        await db.SaveChangesAsync();
        return list;
    });

    protected static async Task<string> TextAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    protected static async Task<HttpResponseMessage> SendAsync(HttpClient browser, string page, string handler, params (string Name, string Value)[] fields)
    {
        var html = await (await browser.GetAsync(page)).Content.ReadAsStringAsync();
        var token = Regex.Match(html, @"name=""__RequestVerificationToken"" type=""hidden"" value=""([^""]+)""").Groups[1].Value;
        return await browser.PostAsync(page + handler, new FormUrlEncodedContent(fields
            .Append((Name: "__RequestVerificationToken", Value: token))
            .Select(f => KeyValuePair.Create(f.Name, f.Value))));
    }
}

/// <summary>The page of an entry: a rating and the progress are never lost without a word; what deletes asks as something dangerous.</summary>
public sealed class ItemPageTests(TrakrFactory site) : PageTests(site), IClassFixture<TrakrFactory>
{
    private Task<ItemRating?> RatingAsync(long itemId) => DbAsync(db => db.ItemRatings.AsNoTracking().FirstOrDefaultAsync(r => r.ListItemId == itemId));

    [Fact]
    public async Task A_note_without_stars_stays_in_the_form_and_only_a_rating_that_existed_is_removed()
    {
        var (browser, admin) = await SignInAsync();
        var item = new ListItem { Title = "Windstille" };
        var list = await NewListAsync(admin.Id, MediaType.Books, item);
        var page = $"/Lists/{list.Id}/Items/{item.Id}";

        var text = await TextAsync(await SendAsync(browser, page, "?handler=Rate", ("MyComment", "Nur eine Notiz")));
        Assert.Contains("Wähl noch Sterne dazu.", text);
        Assert.Contains("Nur eine Notiz</textarea>", text);
        Assert.Null(await RatingAsync(item.Id));

        text = await TextAsync(await SendAsync(browser, page, "?handler=Rate", ("MyComment", "")));
        Assert.Contains("Wähl zuerst Sterne.", text);

        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(browser, page, "?handler=Rate", ("MyStars", "4"), ("MyComment", "Gut"))).StatusCode);
        Assert.Contains("Bewertung gespeichert.", await TextAsync(await browser.GetAsync(page)));

        // The stars taken away while the note still stands there: nothing is deleted yet.
        Assert.Contains("leere auch die Notiz", await TextAsync(await SendAsync(browser, page, "?handler=Rate", ("MyComment", "Gut"))));
        Assert.Equal(4, (await RatingAsync(item.Id))!.Stars);

        Assert.Equal(HttpStatusCode.Redirect, (await SendAsync(browser, page, "?handler=Rate", ("MyComment", ""))).StatusCode);
        Assert.Contains("Bewertung entfernt.", await TextAsync(await browser.GetAsync(page)));
        Assert.Null(await RatingAsync(item.Id));
    }

    [Fact]
    public async Task What_is_unsaved_in_the_other_form_is_saved_too_and_nothing_is_saved_when_one_part_is_wrong()
    {
        var (browser, admin) = await SignInAsync();
        var item = new ListItem { Title = "Die Kartografen", TotalSeasons = 4 };
        var list = await NewListAsync(admin.Id, MediaType.Series, item);
        var page = $"/Lists/{list.Id}/Items/{item.Id}";
        Task<ListItem> StoredAsync() => DbAsync(db => db.ListItems.AsNoTracking().FirstAsync(i => i.Id == item.Id));

        // the rating is sent, the seasons come along
        await SendAsync(browser, page, "?handler=Rate", ("MyStars", "5"), ("Status", "Partial"), ("Seasons", "1"), ("Seasons", "2"), ("WithProgress", "true"));
        Assert.Equal(5, (await RatingAsync(item.Id))!.Stars);
        Assert.Equal((ItemStatus.Partial, "1,2"), ((await StoredAsync()).Status, (await StoredAsync()).WatchedSeasonsData));

        // without the flag the progress stays as it is
        await SendAsync(browser, page, "?handler=Rate", ("MyStars", "3"));
        Assert.Equal(ItemStatus.Partial, (await StoredAsync()).Status);

        // the progress is sent, the rating comes along: a note without stars stops both
        var text = await TextAsync(await SendAsync(browser, page, "", ("Status", "Done"), ("Seasons", "1"), ("MyComment", "Neu"), ("WithRating", "true")));
        Assert.Contains("Wähl noch Sterne dazu.", text);
        Assert.Matches("value=\"Done\"[^>]*checked", text);
        Assert.Equal(ItemStatus.Partial, (await StoredAsync()).Status);

        await SendAsync(browser, page, "", ("Status", "Abandoned"), ("Seasons", "1"), ("MyStars", "2"), ("MyComment", "Neu"), ("WithRating", "true"));
        Assert.Equal(ItemStatus.Abandoned, (await StoredAsync()).Status);
        Assert.Equal((2, "Neu"), ((await RatingAsync(item.Id))!.Stars, (await RatingAsync(item.Id))!.Comment));
    }

    [Fact]
    public async Task Everything_that_deletes_asks_with_the_danger_dialog()
    {
        var (browser, admin) = await SignInAsync();
        var item = new ListItem { Title = "Die Kartografen" };
        var list = await NewListAsync(admin.Id, MediaType.Books, item);
        await DbAsync(async db =>
        {
            var other = new User { Username = Guid.NewGuid().ToString("N"), DisplayName = "Kim" };
            db.Users.Add(other);
            db.ListShares.Add(new ListShare { ListId = list.Id, SharedWithUser = other });
            db.ListShares.Add(new ListShare { ListId = list.Id, Token = Guid.NewGuid().ToString("N") });
            return await db.SaveChangesAsync();
        });

        foreach (var (path, atLeast) in new[] { ("/Lists/Manage", 1), ($"/Lists/Edit/{list.Id}", 1), ($"/Lists/{list.Id}/Share", 2), ($"/Lists/{list.Id}/Items/{item.Id}", 1), ("/Admin/Backup", 1) })
        {
            var tags = Regex.Matches(await (await browser.GetAsync(path)).Content.ReadAsStringAsync(), "<[a-z]+ [^>]*data-confirm=[^>]*>");
            Assert.True(tags.Count >= atLeast, path);
            Assert.All(tags, tag => Assert.Matches("data-confirm-danger|mat-btn--danger", tag.Value));
        }
    }

    [Fact]
    public async Task Adding_and_removing_a_hit_answers_with_the_number_for_the_menu()
    {
        var (browser, admin) = await SignInAsync();
        var list = await NewListAsync(admin.Id, MediaType.Books, new ListItem { Title = "Schon da" });
        async Task<int> OpenAsync(string handler) =>
            JsonDocument.Parse(await TextAsync(await SendAsync(browser, $"/Lists/{list.Id}/Add", handler, ("externalId", "x1"), ("title", "Neu")))).RootElement.GetProperty("open").GetInt32();

        Assert.Equal(2, await OpenAsync("?handler=Add"));
        Assert.Equal(2, await OpenAsync("?handler=Add")); // a second time: it is there already
        Assert.Equal(1, await OpenAsync("?handler=Remove"));
    }
}

/// <summary>A user without own entries, to whom somebody has shared a list read-only.</summary>
public sealed class SharedOnlyTests(TrakrFactory site) : PageTests(site), IClassFixture<TrakrFactory>
{
    [Fact]
    public async Task The_start_page_still_explains_how_to_begin_and_the_entry_says_whose_progress_it_shows()
    {
        var (browser, admin) = await SignInAsync();
        var other = await DbAsync(async db =>
        {
            await db.Lists.Where(l => l.OwnerUserId == admin.Id).ExecuteDeleteAsync();
            var user = new User { Username = "alex", DisplayName = "Alex Demo" };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user;
        });
        var item = new ListItem { Title = "Fremd", Source = ExternalSource.Tmdb };
        var list = await NewListAsync(other.Id, MediaType.Movies, item);
        await DbAsync(async db =>
        {
            db.ListShares.Add(new ListShare { ListId = list.Id, SharedWithUserId = admin.Id, Permission = SharePermission.ReadOnly });
            return await db.SaveChangesAsync();
        });

        var start = await TextAsync(await browser.GetAsync("/"));
        Assert.Contains("Was möchtest du dir merken?", start);
        Assert.Contains("Lege deine erste Liste an", start);
        Assert.Contains(list.Name, start);
        Assert.DoesNotContain("mat-stats", start);

        var page = await TextAsync(await browser.GetAsync($"/Lists/{list.Id}/Items/{item.Id}"));
        Assert.Contains("Stand von Alex Demo", page);
        Assert.DoesNotContain("Mein Stand", page);
        Assert.Contains("TMDb", page);
    }
}
