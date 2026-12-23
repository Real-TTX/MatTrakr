using MatPlatform;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using MatTrakr.Data;
using MatTrakr.Platform;
using MatTrakr.Services;

var builder = WebApplication.CreateBuilder(args);

// --- Persistent data location (SQLite DB + optional mounted config) ----------
// In Docker this is the mounted volume (/app/data); locally it defaults to
// <contentRoot>/data. The folder holds the DB and a config/settings.json that
// can be edited without rebuilding the image.
var dataPath = builder.Configuration["Storage:DataPath"]
    ?? Path.Combine(builder.Environment.ContentRootPath, "data");
Directory.CreateDirectory(dataPath);
Directory.CreateDirectory(Path.Combine(dataPath, "config"));

builder.Configuration.AddJsonFile(
    Path.Combine(dataPath, "config", "settings.json"),
    optional: true, reloadOnChange: true);

var dbPath = Path.Combine(dataPath, "mattrakr.db");

// Persist DataProtection keys in the volume so antiforgery/data-protected
// payloads survive image rebuilds (the dev workflow rebuilds on every change).
var keysPath = Path.Combine(dataPath, "keys");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("MatTrakr");

// --- Services ----------------------------------------------------------------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ListAccessService>();
builder.Services.AddScoped<ShelfService>();
builder.Services.AddScoped<MediaSearchService>();
builder.Services.AddSingleton(sp =>
    new SettingsService(dataPath, sp.GetRequiredService<IConfiguration>()));
builder.Services.AddScoped(sp => new BackupService(
    dbPath, dataPath,
    sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<ILogger<BackupService>>()));
builder.Services.AddScoped(sp => new InstanceStatusService(sp.GetRequiredService<AppDbContext>(), dbPath));

// The Mat platform contract (MatDesign docs/PLATFORM.md): /api, /api/health, /api/state, /api/configure, /api/actions,
// MAT_API_KEY and the optional MATIDENTITY_* variables. The package MatPlatform (a copy in MatPlatform/) serves the
// endpoints; TrakrPlatform describes MatTrakr and supplies the values.
var platform = builder.AddMatPlatform<TrakrPlatform>(TrakrPlatform.Describe);

builder.Services.AddHttpClient("TMDb", c =>
{
    c.BaseAddress = new Uri("https://api.themoviedb.org/3/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHttpClient("GoogleBooks", c =>
{
    c.BaseAddress = new Uri("https://www.googleapis.com/books/v1/");
    c.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddHttpClient("OpenLibrary", c =>
{
    c.BaseAddress = new Uri("https://openlibrary.org/");
    c.Timeout = TimeSpan.FromSeconds(10);
    c.DefaultRequestHeaders.UserAgent.ParseAdd("MatTrakr/1.0");
});

var authentication = builder.Services
    .AddAuthentication(AuthConstants.Scheme)
    .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(AuthConstants.Scheme, _ => { });

// Sign-in through MatIdentity, only when MATIDENTITY_AUTHORITY is set (nothing changes without it). The person is signed
// in with MatTrakr's own DB-backed session by TrakrIdentityUsers; the OpenID Connect handler still needs a scheme that
// can sign in and out, which is this cookie (it never carries a sign-in of its own).
if (platform.IdentityEnabled)
{
    authentication.AddCookie(AuthConstants.ExternalScheme, o => o.Cookie.Name = "MatTrakr.External");
}
authentication.AddMatIdentitySignIn<TrakrIdentityUsers>(platform, o =>
{
    o.CookieScheme = AuthConstants.ExternalScheme;
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
});

if (platform.IdentityEnabled)
{
    // Behind a reverse proxy the address MatIdentity sends the browser back to (/signin-oidc) must be the public https one.
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.AdminOnly, p => p.RequireRole(nameof(UserRole.Admin)));
    options.AddPolicy(Policies.ManagerOrAdmin, p =>
        p.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Verwalter)));
});

builder.Services.AddRazorPages(options =>
{
    // Everything requires auth by default; carve out the public/anonymous areas.
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToFolder("/Account");
    options.Conventions.AllowAnonymousToFolder("/Public");
    options.Conventions.AllowAnonymousToPage("/Error");
    options.Conventions.AuthorizeFolder("/Admin", Policies.AdminOnly);
});

var app = builder.Build();

// --- Migrate + seed on startup ----------------------------------------------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (await MigrationLock.ReleaseStaleAsync(db.Database))
        app.Logger.LogWarning("Removed a migration lock left behind by a process that was stopped while it migrated the database.");
    await db.Database.MigrateAsync();
}
await DbSeeder.SeedAsync(app.Services);

// --- Pipeline ----------------------------------------------------------------
if (platform.IdentityEnabled)
{
    app.UseForwardedHeaders();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

// Serve static files, teaching the middleware the .webmanifest MIME type.
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions { ContentTypeProvider = contentTypes });

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

// Force a password change before anything else once flagged.
app.UseMiddleware<MustChangePasswordMiddleware>();

app.MapRazorPages();
app.MapMatPlatform();

// Serves locally-stored cover images (manual entries). Public like other covers.
app.MapGet("/media/cover/{id:long}", async (long id, AppDbContext db) =>
{
    var cover = await db.ItemCovers.AsNoTracking().FirstOrDefaultAsync(c => c.ListItemId == id);
    return cover is null
        ? Results.NotFound()
        : Results.File(cover.Data, cover.ContentType);
});

app.Run();
