<div align="center">

<img src="src/MatTrakr/wwwroot/icons/icon-192.png" width="96" alt="MatTrakr" />

# MatTrakr

**Keep track of what you have read and watched — in the browser.**

Your own lists for movies, series and books, with real cover art, seasons, personal
ratings and sharing. One container, no cloud, no third-party account.

</div>

![The start page: the row "Weiterschauen & weiterlesen" with covers and progress, the key numbers and a card per list](docs/images/home.png)

---

## What this is about

Streaming apps forget what you meant to watch, and a note on your phone forgets the cover.
MatTrakr is a small, self-hosted tracker: create lists for **movies, series and books**,
search real metadata with posters from TMDb and Google Books, mark what you have seen or read,
and rate it. Lists are personal but can be **shared** — so a household can see who watched what
and how everyone liked it. It runs as a single container and stores everything in one SQLite
file.

## At a glance

**Lists & items**
- The start page shows what comes next (**Weiterschauen / Weiterlesen**), the key numbers and every list with its newest covers and progress
- Personal lists per user; **Filme, Serien and Bücher** are created automatically for every new account
- **Realtime search with covers**: TMDb for movies and series, Google Books for books
  (with an Open Library fallback when Google is rate-limited)
- **Add your own entries by hand** — title, year, author/original title, description and an
  uploaded cover image (stored in the database, so it is part of the backup)
- Move items between lists (only within the same type), no duplicates per list
- Status tabs with counts, search and sorting above every list; an entry without a picture gets a drawn cover with its title

**Progress & ratings**
- Status **Ungesehen / Gesehen** (or **Ungelesen / Gelesen**), plus **Teilweise** and **Abgebrochen**
- **Per-season tracking** for series: tick the seasons you have seen, or *Alle / Keine*; the
  status follows automatically and the cover shows how far you are
- **Personal 5-star ratings** with an optional comment — one per person per item; everyone with
  access to the list sees *who* rated it *how*

**Sharing & roles**
- Share a list with a **registered user** (read-only or edit), or hand out a **public read-only
  link** (secret token, no login needed)
- Roles **Admin, Verwalter, User**; an admin can **assign** a Verwalter to edit someone else's list

**Personalisation**
- **Light, dark and system** themes; the whole UI, including the menu, adapts
- **Pin lists as favourites** to the sidebar and put them in your **own order**
- Choose where the status mark sits on a cover (a small mark in the corner, or with its word along the bottom)
- **Installable as a PWA** (add to home screen), mobile-first layout

**Operations**
- Local sign-in, **DB-backed sessions that survive a container restart**
- **Backup & Restore** in the admin area: download the database, or replace it from a file
  (a safety copy of the previous state is kept)
- API keys are managed in the UI (*Administration → Einstellungen*) and take effect without a restart

## Screenshots

### A list

![The list Bücher: name and progress, status tabs with counts, search and sorting, covers with the status mark and my stars](docs/images/list-books.png)

### One entry: status, seasons and ratings

![A series with its cover, facts and description; below the status, the seasons (2 of 3 seen), my rating with a note and the ratings of others](docs/images/item.png)

Every type shares this page: the status (for a series also the seasons), an optional move to another list, then your
rating with a note and the ratings of everyone who shares the list.

### Adding

![The search for a book: hits with cover, author, year and description, each with a button to add it](docs/images/add.png)

The hits come while you type. One click adds a title, another one takes it out again. What the search does not know is
entered by hand, with a cover you search, upload and crop, or link.

### Managing, sharing and administration

| Listen verwalten | Public link | Administration |
|---|---|---|
| ![Manage lists: progress, pin to the menu, order, share, edit and delete](docs/images/manage.png) | ![A list opened through its public link, without a sign-in](docs/images/shared-link.png) | ![Admin settings for the TMDb and Google Books API keys](docs/images/settings.png) |

*Listen verwalten* pins lists to the menu and puts them in your **own order**. Administrators switch between
*Listen* and *Administration* (users, assignments, settings, backup) at the foot of the menu.

### Dark theme and on the phone

![The list Bücher in the dark theme](docs/images/list-books-dark.png)

| Start | A list | An entry |
|---|---|---|
| ![The start page on a phone](docs/images/mobile-home.png) | ![The list Serien on a phone: two covers per row](docs/images/mobile-series.png) | ![An entry on a phone](docs/images/mobile-item.png) |

### Sign-in

| Local account | With MatIdentity configured |
|---|---|
| ![Sign-in screen with user name and password](docs/images/login.png) | ![Sign-in screen with the "Mit MatIdentity anmelden" button above the local form](docs/images/login-matidentity.png) |

Out of the box MatTrakr signs in with its own accounts. With `MATIDENTITY_AUTHORITY` set, visitors go
straight to MatIdentity; the local form stays reachable at `/Account/Login?local=1` (right).

## Quick start

Ready-made images are published to the GitHub Container Registry:

| Tag | Built from | Use it for |
|---|---|---|
| `ghcr.io/real-ttx/mattrakr:latest` | `main` | releases |
| `ghcr.io/real-ttx/mattrakr:nightly` | `dev` | the newest features |

### 1. Just run it

Copy this into `docker-compose.yml` and start it:

```yaml
services:
  mattrakr:
    image: ghcr.io/real-ttx/mattrakr:latest
    container_name: mattrakr
    restart: unless-stopped
    ports:
      - "9242:9242"
    volumes:
      - mattrakr-data:/app/data

volumes:
  mattrakr-data:
```

```bash
docker compose up -d
```

Open **http://localhost:9242** and sign in with **`admin` / `admin`** — you are asked for a
password of your own right away. The `mattrakr-data` volume keeps the database, the configuration
and the session keys, so an update is just `docker compose pull && docker compose up -d`.

Without Compose:

```bash
docker run -d --name mattrakr -p 9242:9242 -v mattrakr-data:/app/data \
  ghcr.io/real-ttx/mattrakr:latest
```

### 2. Add the cover search

Book search works out of the box. **Movies and series need a free TMDb API key**: create one at
[themoviedb.org/settings/api](https://www.themoviedb.org/settings/api), then paste it in the UI
under **Administration → Einstellungen** and hit *Speichern & TMDb testen*. It takes effect immediately —
no restart. A Google Books key is optional and only raises the daily quota.

You can also set the keys ahead of time as environment variables (`Tmdb__ApiKey`,
`GoogleBooks__ApiKey`) or in the mounted `data/config/settings.json`.

### 3. From source

```bash
docker compose -f docker-compose.release.yml up -d          # runs the published image
docker compose -f docker-compose.dev.yml up -d --build      # development stack (local build)
```

Locally without Docker:

```bash
dotnet run --project src/MatTrakr
dotnet test                                                  # the tests (xunit, the app in memory, no Docker)
```

### Settings that matter

| Variable | Default | Meaning |
|---|---|---|
| `ASPNETCORE_URLS` | `http://+:9242` | Address/port inside the container |
| `Storage__DataPath` | `/app/data` | Data directory (SQLite, config, keys) |
| `MATTRAKR_ADMIN_PASSWORD` | `admin` | Initial password for `admin` on first start |
| `Tmdb__ApiKey` | – | TMDb key for movie/series search (or set it in the UI) |
| `GoogleBooks__ApiKey` | – | Optional Google Books key (higher quota) |
| `MAT_API_KEY` | – | Key for the platform API (`X-Api-Key` on `/api/state`, `/api/configure`, `/api/actions`); unset = only a MatIdentity token is accepted |
| `MATIDENTITY_AUTHORITY` | – | Address of MatIdentity (`https://id.example.com`); set = sign-in through MatIdentity |
| `MATIDENTITY_CLIENT_ID` | `mattrakr` | The client of MatTrakr in MatIdentity (also the audience of the tokens accepted on `/api`) |
| `MATIDENTITY_CLIENT_SECRET` | – | Its secret |
| `MATIDENTITY_INTERNAL_URL` | – | Optional: where MatTrakr reaches MatIdentity from inside Docker (`http://matidentity:2300`); the browser keeps using `MATIDENTITY_AUTHORITY` |

None of the `MAT_*` / `MATIDENTITY_*` variables is required; without them MatTrakr behaves exactly as before.
[Mattiverse](https://github.com/Real-TTX/Mattiverse) sets them when it installs the app.

### Platform API

MatTrakr follows the platform contract of the Mat apps
([MatDesign docs/PLATFORM.md](https://github.com/Real-TTX/MatDesign/blob/dev/docs/PLATFORM.md)), through the shared
package MatPlatform (copied into [`src/MatTrakr/MatPlatform`](src/MatTrakr/MatPlatform), never edited there), so that
Mattiverse can show, watch and set it up:

| Endpoint | What | Access |
|---|---|---|
| `GET /api` | the description of the app: pages, tiles, settings, actions, roles (German or English by `Accept-Language`) | anonymous |
| `GET /api/health` | `ok` / `degraded` / `down` with the checks `database` and `administrators` (503 for `down`; the Docker `HEALTHCHECK` calls it) | anonymous |
| `GET /api/state`, `GET /api/state/{key}` | the tiles: active users, lists, entries, watched or read, ratings, shared lists, uploaded covers (bytes), database size (bytes), last change, TMDb search ready | key or token |
| `GET` / `PUT /api/configure` | the two API keys of *Administration → Einstellungen* (`tmdbApiKey`, `googleBooksApiKey`); secrets, only ever sent back as `{"isSet": true\|false}`; `""` clears one | key or token |
| `POST /api/actions/{id}` | `testTmdb` (checks the TMDb key), `cleanupSessions` (deletes expired sessions); the links `openAdmin`, `openSettings`, `openBackup` open the admin pages | key or token |

The roles offered to MatIdentity are `admin`, `verwalter` and `user` (Administrator, Verwalter, User).

### Sign-in through MatIdentity

With `MATIDENTITY_AUTHORITY` set, a visitor who is not signed in goes straight to MatIdentity (OpenID Connect, code
with PKCE) and comes back signed in. The local sign-in stays reachable at **`/Account/Login?local=1`** (the way in for
the administrator when MatIdentity is down; it is also shown when MatIdentity cannot be reached).

- Register MatTrakr in MatIdentity with the redirect address `https://<mattrakr>/signin-oidc`, the signed-out address
  `https://<mattrakr>/signout-callback-oidc` and the back-channel logout address `https://<mattrakr>/signout-backchannel`.
- The person is found by the claim `sub`; at the first sign-in a new user (with the three default lists and no local
  password) is created.
- An existing user whose **user name is the e-mail address** is **not** linked by the name alone (anyone can register or
  rename an account to someone else's address). The person lands on `/Account/Login?local=1&link=1` ("Hier gibt es schon
  ein Konto ..."), and the account is linked only when exactly that account signs in there once with its password (then it
  follows the role claim and keeps the ID token for the sign-out, and the log says so). Another account signing in links
  nothing; *Nicht verbinden* cancels. The pending link is a protected cookie of MatTrakr that lasts 10 minutes. A deactivated
  match is refused; a match without any password, or several, get a new user beside them.
- When MatIdentity sends the claim `role` (`admin`, `verwalter`, `user`), MatTrakr follows it at every sign-in (the last
  active administrator is never demoted); without it, the roles stay as set in *Administration → Benutzer*.
  Deactivated users are refused.
- Signing out ends the session in MatTrakr and at MatIdentity.
- Signing out at MatIdentity (or an administrator ending the person's sessions there) ends them in MatTrakr too: MatIdentity
  posts a signed logout token to `POST /signout-backchannel` (MatPlatform 1.4.0, only with `MATIDENTITY_AUTHORITY`). A token
  with a `sid` deletes the sessions started with that MatIdentity session, one with `sub` alone every session of the linked
  user; the browser of a deleted session is signed out at its next request.

### The `/app/data` volume

```
/app/data
├─ mattrakr.db     SQLite database (lists, items, covers, ratings, users, sessions)
├─ config/         settings.json (API keys, admin-editable)
└─ keys/           DataProtection keys (sessions & antiforgery survive restarts)
```

Cover images for manual entries live **inside the database**, not on disk — a backup of
`mattrakr.db` is therefore complete. External covers (TMDb/Google) are only stored as URLs.

## How it is built

- **ASP.NET Core 10** Razor Pages, **EF Core** with SQLite, custom cookie auth with DB-backed sessions
- The look is **MatUi**, the design system of the Mat apps ([MatDesign](https://github.com/Real-TTX/MatDesign)):
  one accent colour (`data-app="mattrakr"`), a shell with menu, breadcrumb and drawer, dialogs instead of
  browser pop-ups, light/dark/system theming, the look `airy` (`data-look` on `<html>` in every layout, MatDesign rule COLOR-12). The toolkit is **copied** into
  [`src/MatTrakr/wwwroot/matui`](src/MatTrakr/wwwroot/matui) so the app works offline and as a PWA; refresh it
  with `scripts/update-matui.ps1`. Only what is specific to MatTrakr (covers and their status marks, the start
  page, the head of an entry, seasons, search hits) lives in [`wwwroot/css/app.css`](src/MatTrakr/wwwroot/css/app.css)
- `ShelfService` reads the start page, the lists and the counts with a fixed number of queries; the pages only show them
- Reusable partials (cover, tile, list head, empty state, toolbar, pagination, form actions) that emit MatUi markup; **plain JavaScript**, no build step
- Metadata via `IHttpClientFactory` — TMDb, Google Books, Open Library fallback
- Uploaded covers as BLOBs in a separate table, served from `/media/cover/{id}`
- Passwords hashed with `PasswordHasher`, DataProtection keys persisted to the volume

## Branches & versioning

| Branch | Purpose | Version |
|---|---|---|
| `main` | Release | `<major>.<minor>.<build>-<yyyyMMdd>` |
| `dev` | Development | `nightly-<build>-<yyyyMMdd>` |
| local | – | `local-<yyyyMMdd>` |

`Major`/`Minor` live in [`VERSION`](VERSION), the build number comes from the GitHub action
(`github.run_number`). Every push to `main`/`dev` publishes an image to the GitHub Container
Registry.
