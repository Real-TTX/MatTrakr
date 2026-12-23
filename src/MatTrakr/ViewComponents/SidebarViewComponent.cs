using Microsoft.AspNetCore.Mvc;
using MatTrakr.Data;
using MatTrakr.Services;

namespace MatTrakr.ViewComponents;

/// <summary>One list in the menu with the number of its open entries.</summary>
public sealed record SidebarList(TrackList List, ListAccess Access, int Open);

public class SidebarViewModel
{
    /// <summary>The user's own pinned lists, in the user's order.</summary>
    public List<SidebarList> Own { get; set; } = new();
    /// <summary>Lists of others that are shared with or assigned to the user.</summary>
    public List<SidebarList> Shared { get; set; } = new();
    /// <summary>Every list the user may add to (also the ones that are not pinned): the targets of "Hinzufügen".</summary>
    public List<TrackList> Editable { get; set; } = new();
    public bool IsAdmin { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
}

/// <summary>The menu: the lists visible to the user and, for an administrator, the administration as a second area.</summary>
public class SidebarViewComponent : ViewComponent
{
    private readonly ListAccessService _access;
    private readonly ShelfService _shelf;
    private readonly ICurrentUser _currentUser;

    public SidebarViewComponent(ListAccessService access, ShelfService shelf, ICurrentUser currentUser)
    {
        _access = access;
        _shelf = shelf;
        _currentUser = currentUser;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var model = new SidebarViewModel();
        if (_currentUser.UserId is { } userId)
        {
            var visible = await _access.GetVisibleListsAsync(userId);
            // The menu shows the pinned own lists plus every shared/assigned list.
            var shown = visible.Where(v => v.Access != ListAccess.Owner || v.List.IsFavorite).ToList();
            var counts = await _shelf.GetCountsAsync(shown.Select(v => v.List.Id).ToList());

            foreach (var v in shown)
            {
                var entry = new SidebarList(v.List, v.Access, counts.GetValueOrDefault(v.List.Id, StatusCounts.Empty).Open);
                (v.Access == ListAccess.Owner ? model.Own : model.Shared).Add(entry);
            }

            model.Editable = visible.Where(v => v.Access >= ListAccess.Edit).Select(v => v.List).ToList();
            model.IsAdmin = HttpContext.User.IsInRole(nameof(UserRole.Admin));
            model.DisplayName = HttpContext.User.FindFirst(AuthConstants.DisplayNameClaim)?.Value ?? "";
            model.RoleName = Ui.RoleName(model.IsAdmin ? UserRole.Admin
                : HttpContext.User.IsInRole(nameof(UserRole.Verwalter)) ? UserRole.Verwalter : UserRole.User);
        }
        return View(model);
    }
}
