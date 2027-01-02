# ReAchieve - Specification

Status: agreed through an interview with the owner on 2026-12-15. Implementation is in progress (see the GitHub milestones). This document is the authority for implementation. If reality disagrees with it, update this file in a PR and say so in the PR description; never drift silently.

The owner does not write the code. A coding agent implements this spec, working autonomously (see "Workflow").

## 1. Problem

Steam does not tell you when a game you had completed (100% achievements) gets new achievements and silently drops below 100%. The owner wants a personal dashboard that detects this reliably, shows where it happened, and keeps it flagged until completion is regained. It should also be a useful overview of achievements in general.

## 2. Goals

1. Detect and permanently flag games that lost completion because achievements were added, and show exactly which achievements are new.
2. Show profile summary, game list, per-game achievements, rarity and "next to complete" games.
3. Run locally, cheaply and safely, with a daily automatic refresh and manual refresh options.
4. Keep the Steam API key and personal configuration out of git, logs and the browser.
5. Be easy to change later, especially the UI.

Success for v1: the owner runs the app locally, sees their data, gets a notification when a completed game loses completion, and the history persists across restarts.

## 3. Non-goals for v1

- Multi-user support, any login, Steam sign-in (OpenID).
- A lookup box for other people's profiles (profiles exist, but only ones the owner adds; one active at a time).
- Hosting or cloud deployment (Azure is a later milestone; Core and Infrastructure stay reusable).
- An installer and auto-update.
- Email or push notifications.
- Charts (for example unlocks over time), friend comparison.
- Caching icon images on disk (icons load from Steam's CDN by URL).
- Scraping the Steam community page for hidden-achievement text.
- Customisable rules or filters on "Next to get".
- Mobile-specific design, localisation (UI is English only).
- Free-to-play filtering (all games returned are shown).

## 4. Decisions and reasons

| # | Decision | Reason |
|---|----------|--------|
| D1 | Personal tool, single owner, no login | Local, single-user; goal is personal usefulness. |
| D2 | SteamID and API key never hardcoded or committed | Owner requirement. |
| D3 | Secrets: User Secrets and environment variables as fallback; UI-set values (encrypted) override | Works from either side; fresh setup possible without the UI. |
| D4 | API key write-only in UI ("set" or "not set"); SteamID64 is visible | SteamID is public; the key is the real secret. |
| D5 | Detection by per-game snapshots compared by achievement API name | Reliable: shows which achievements are new, avoids false alarms. |
| D6 | A game missing or failing in a fetch is "unknown", never "lost completion" | Avoid false events from API errors. |
| D7 | Snapshots stored only on change | Keeps the database small (about 10-50 KB per day). |
| D8 | Blazor Server (interactive, no prerendering) and Bootstrap, strictly layered. Replaced Blazor Hybrid on 2026-12-18 | Agents can see the running UI in a browser and design tweaks hot reload. No hand-written JavaScript. |
| D9 | SQLite via EF Core, provider-neutral code | No server needed; moving to SQL Server or Azure SQL stays a small change. |
| D10 | One database with a `ProfileId` (SteamID64) column on all profile-owned tables, plus an EF Core global query filter | One migration history, easy cross-profile work later; isolation proven by tests. |
| D11 | One self-contained win-x64 exe that runs a web server on loopback only and opens the default browser; one instance per data root (2026-12-18). No console window; a tray icon instead (2026-12-27) | The owner double-clicks it; free, and the key never leaves the machine except to Steam. |
| D12 | Daily refresh due once per local calendar day (new day at 00:00 local) | Works for a PC that is not always on. |
| D13 | Test-first on Core logic, xUnit v3, fake HTTP only | Owner requirement. |
| D14 | Autonomous GitHub workflow with hard stops | Owner requirement. |
| D15 | Hidden achievements show "Hidden" until unlocked | The official API does not return their description text (R1, settled in Milestone 1). |
| D16 | All games from `GetOwnedGames` with `include_played_free_games` are shown, plus the games added by the special rules of 5.2 | Owner chose simplicity; can filter later. Steam leaves some games out of the list. |
| D17 | No-achievement games are excluded from achievement views but kept in a separate list | Owner requirement. |

## 5. Requirements

### 5.1 Secrets and configuration

- No SteamID or API key in source, config files in the repo, test data or logs.
- `appsettings.json` has empty placeholders only (`Steam:ApiKey`, `Steam:SteamId`).
- Resolution order for the API key: UI-stored value, then User Secrets (development) and environment variables. Environment variables win over User Secrets. User Secrets are read only in Development: `dotnet run`, `dotnet watch` and Visual Studio start so through the Web project's launch profile; the published exe does not.
- UI "Configure new" for the API key (global) and for adding a profile by SteamID. Both are write-only forms with password-type fields, and values are never shown again, never logged and never put in a URL.
- Custom validation attributes in Core: `[SteamId64]` (exactly 17 digits starting with `7656119`) and `[SteamApiKey]` (exactly 32 hexadecimal characters). These are format checks only; no network calls inside attributes.
- The API key is test-called against Steam before saving. A failed test does not overwrite the old key.
- Adding a SteamID fetches the name and avatar (`GetPlayerSummaries`) and shows them with the SteamID64 in the profile list. An invalid or already listed SteamID, or one Steam knows no profile for, adds nothing. If the fetch fails (or no key is set), the profile is added without them. The first profile is selected; the selection is remembered across restarts.
- At startup the configured SteamID (`Steam:SteamId`) is added to the profile list if it is not there, and is selected if no profile is selected. The selection of the last run wins over the configured SteamID. A missing name and avatar (of any listed profile) are fetched when a key is set; a failed fetch does not stop the app and is tried again at the next start. An invalid value adds nothing.
- Stored API key is encrypted with ASP.NET Core Data Protection. The key ring lives outside the repo (under `%LOCALAPPDATA%`) and is protected by Windows DPAPI. After moving the database to another machine, the key must be entered again.
- The app fails to start with a clear message only if neither a UI-stored nor a fallback key exists AND the owner tries to refresh; startup itself shows a "configure" page instead.
- The app listens with plain HTTP on loopback only (default `http://localhost:5080`, setting `Web:ListenUrl`); any other address stops it before it listens, and requests for other host names are refused. The exe carries its files itself, opens the default browser when started (`Web:OpenBrowser`) and has no console window: an icon in the notification area opens the dashboard (double-click or "Open dashboard") and stops the app ("Exit"). If it cannot start, a message box says so. Development runs keep their console and have no icon.
- The Steam key goes only to Steam, never into the page.
- Only one instance runs per data root. A second start opens the browser to the running one (at the configured address) and exits.

### 5.2 Steam data

- `GetOwnedGames` with `include_played_free_games=true` and `include_appinfo=true`: one call, lists all games. It also gives total playtime (`playtime_forever`) and two-week playtime (`playtime_2weeks`, left out when zero). Whether `playtime_2weeks` is sent when the API key belongs to another account than the SteamID is not verified; the log says how many games had it.
- Special rules add games that Steam leaves out of `GetOwnedGames` although `GetPlayerAchievements` answers for them. Current rules:
  - Half-Life 2 (220) in the list adds Half-Life 2: Episode One (380) and Half-Life 2: Episode Two (420).
- Each special rule is one class behind `IOwnedGamesRule` (Core, `OwnedGames/`) and one line in `OwnedGamesRuleRegistration` (Infrastructure); removing the line turns it off. The refresh engine knows no particular rule. Rules see only Steam's own list. A game is never added twice and Steam's own entry wins. An added game has no playtime or last-played date and is otherwise treated like any listed game in every refresh, so after its first fetch a soft refresh skips it (unchanged playtime) and the hard refresh covers it. See 5.4 for a refused one.
- `GetPlayerAchievements` per game: all achievements as they exist now (API name, unlocked flag, unlock time, name and description if returned). This is the only call detection needs.
- `GetSchemaForGame` (names, descriptions, icons) and `GetGlobalAchievementPercentagesForApp` (rarity) are cached and loaded lazily: schema refetched when a game's achievement count changes; global percentages cached 7 days and loaded when needed (not needed for detection).
- Achievement icons: the schema's addresses under `/steamcommunity/public/images/apps/` have no icons for newer games, so they are shown from `https://shared.akamai.steamstatic.com/community_assets/images/apps/` (rewritten when displayed; stored values are unchanged).
- Header images load from `https://cdn.akamai.steamstatic.com/steam/apps/{appid}/header.jpg`. Only when that fails, the real path is asked from the public `IStoreBrowseService/GetItems` (no key, no SteamID; batched, kept in memory while the program runs, apart from the refresh's requests) and loaded from `https://shared.akamai.steamstatic.com/store_item_assets/`. A game without one shows an empty box.
- Games with no achievements (HTTP 400 with the error "Requested app has no stats" from `GetPlayerAchievements`, or an empty list) are stored as "no achievements" and listed separately. They are re-checked on every hard refresh. A game whose GetPlayerAchievements still answers HTTP 500 after the retries is also stored as "no achievements" when GetSchemaForGame then answers successfully with none (see 5.4 and R2).
- Hidden achievements show "Hidden" until unlocked: neither `GetSchemaForGame` nor `GetPlayerAchievements` returns their description text (R1). Whether text appears for a hidden achievement the player has unlocked is not verified.
- Two-week playtime is saved by every successful hard, soft and retry refresh for all saved games, and cleared for a game that has none in the list or is not listed. Home shows it with the time it was read, and not at all when that is more than 14 days ago. With none saved, Home says only that. No Steam Deck or per-platform playtime.
- All timestamps are stored in UTC and displayed in the user's local time zone.
- Expected scale: a large library of about 2,000 games (half with achievements). A hard refresh is about 2,100 calls (a few minutes); first-run extra display data is about 30-100 MB of API responses.

### 5.3 Refresh behaviour

Four modes:

1. **Hard refresh:** checks every game and runs every detection. This is also the daily job.
2. **Soft refresh:** only incomplete games that have achievements and whose total playtime (`playtime_forever` in the owned-games list) differs from the playtime saved at the game's last successful fetch by a hard, soft or retry refresh, or whose saved playtime is unknown (for example after an upgrade, or a game never fetched by a bulk refresh). Games with unchanged playtime are skipped, counted as skipped and not as failed; their saved playtime is not overwritten. The two-week window is not used for this test. It detects newly unlocked achievements and regained completion. By design it cannot detect lost completion, no-achievement games gaining achievements, or unlocks that happen without play time (late-syncing unlocks); the daily hard refresh covers those, and the UI shows "last full check" beside it. Progress, the refresh log and the result text count only the games fetched and say how many were skipped. It reads the owned games first and writes nothing for completed or no-achievement games, except their two-week playtime.
3. **Per-game refresh:** on the game detail page; re-fetches one game and runs every detection for it (also usable for no-achievement games). It works on games already saved and leaves playtime, two-week playtime and last played as they are. It reads the owned games first: a game Steam no longer lists is not fetched, nothing is saved and no event fires (D6), and the refresh fails.
4. **Retry failed games:** fetches only the games that failed in the latest hard or soft refresh that recorded failures and have not been fetched successfully since (a later successful hard refresh without failures leaves none). Saved or not: the first successful fetch of an unsaved game is its baseline, with no events; a saved one gets every detection. It is a bulk refresh: the owned games are read first (a game Steam no longer lists is not fetched), the rules of 5.4 apply over the games it fetches, progress and a refresh log row are written, and it does not count as a full check. Offered on Refresh history (not Home) with the names of the games. A failed game that is not saved is not linked to a detail page.

Rules:

- Only one bulk refresh (hard, soft or retry) at a time; a second request is refused with a message. A per-game refresh may run during a bulk refresh unless it is for the same game.
- Progress is shown live (Blazor); the result is stored in the refresh log.
- Daily job: a hosted background service inside the app. It checks every few minutes whether a hard refresh is due: due when no successful hard refresh exists on the current local calendar day (by the time it started) and the configured earliest time (default 00:00) has passed. If the app starts later in the day, it runs about 30 seconds after startup. The last successful run is stored in the database. After a failure there is a one-hour cool-down, with one "refresh failed" notification (not one per retry): retries stay quiet until a hard refresh succeeds. A failure is a hard refresh that was aborted or failed, manual ones included; a cancelled one (for example the app closed during the fetch) is not. The job refreshes the profile selected in the UI, or the configured SteamID while none is selected, and does nothing without an API key or without that profile in the profile list.
- The app is started manually (the exe); no Windows autostart in v1. The daily job runs only while the app runs (its tray icon is there); closing the browser does not stop it.

### 5.4 Errors, retries, rate limits

- Concurrency is limited (default 4 parallel requests) with a short delay between batches.
- On HTTP 429 or 5xx: exponential backoff, default up to 3 attempts, honouring `Retry-After`. Use `Microsoft.Extensions.Http.Resilience` or Polly.
- A game that still fails is recorded as "unknown" for that refresh, listed in the refresh result, and never causes a lost-completion event. So is a game whose fetch or save raises an unexpected error.
- Exception to that, for HTTP 500 only (owner decision, issue #158): Steam answers 500 instead of 400 for some games that have no achievements. When GetPlayerAchievements still fails with 500 after the retries, GetSchemaForGame is asked for that game (only then). Only a successful answer with no achievements (HTTP 200 with an empty game object or an empty list) stores the game as "no achievements", like the 400 case (empty baseline snapshot, listed separately). A schema with achievements, a failed schema call or any other status leaves the game "unknown". A game whose last snapshot had achievements is never changed to no achievements this way (D6). This holds for hard, soft, per-game and retry refreshes.
- A hard refresh in which no game could be checked is a failed refresh: nothing is saved, a "refresh failed" notification is created, and it does not count as a successful full check.
- A hard refresh saves nothing until every game has been fetched, so an abort leaves all data as it was. Once saving has started it runs to the end. A game refreshed on its own during the run is fetched again while saving; a 401 or 403 on that second fetch makes only that game "unknown".
- These rules hold for a soft refresh too, over the games it fetches (the sanity check looks at the whole owned list, as for a hard refresh).
- A per-game refresh asks for the owned games once, before the fetch: refused or private aborts; a game not in the list, or a list that cannot be read, is a failed refresh of that game, and so is a refused fetch of a listed game. A per-game refresh that does not succeed creates a "refresh failed" notification linked to the game; a successful one creates no "refresh finished" notification.
- Invalid or missing key, or a private profile: abort the whole refresh immediately, create a "refresh failed" notification with a plain explanation, and leave all existing data untouched.
- A 401 or 403 on the fetch of one game does not by itself mean that: Steam can answer 403 "Profile is not public" for a single app while the profile is public. The refresh asks for the owned games again:
  - If that is refused (401 or 403) or says the profile is private, abort as above.
  - If that fails in any other way, the refusal cannot be explained: the refresh fails, with a "refresh failed" notification and nothing saved.
  - If it succeeds, only that game is "unknown". The check is repeated after the 2nd, 4th, 8th and so on refused game, and once more before saving if a game was refused since the last check.
  - If games were refused and no game's achievements could be read, abort anyway: the refusal is then not about single games.
- A game added by a special rule (5.2) whose fetch answers 403 and that has never been saved is left out quietly by a bulk refresh: it is not checked, failed or unknown, and the owned games are not asked for again because of it. Once saved, it follows the rules above.
- Sanity check: if a hard refresh finds fewer than a configurable share (default 50%) of the previously known games (the games stored for the profile; games new in the list do not count), treat it as suspect and abort without saving, with a "refresh failed" notification.
- Concurrency, delay, retry count, backoff base and the sanity threshold are configurable on the settings page.

### 5.5 Detection and data model

- Current-state tables: `Profile`, `Game`, `GameAchievement` (API name, unlocked flag, unlock time, cached display data).
- `GameSnapshot`: timestamp, total, unlocked, completed flag, and a compact serialized set of API names. Written only when totals (the total or the unlocked count) or the API-name set differ from the last snapshot, so a completion by unlocking is recorded (M2-16). The first fetch of each game is a baseline. A snapshot does not record which names were unlocked; newly unlocked and newly locked achievements are found by comparing with the current-state `GameAchievement` rows (M2-17). A game whose last snapshot had achievements and whose fetch returns none is "unknown" for that refresh (D6): no snapshot and no events (M2-19).
- Events: lost completion (was 100% in an earlier snapshot, now below), completion regained, new achievements (with name, description, global % when known), removed achievements (reported separately), and a no-achievement game gaining achievements.
- `Game.LostCompletionSince`: set when the lost-completion event fires (an existing time is kept), cleared when 100% is regained; set from the events, whether or not a snapshot is written (M2-23, M2-28). "Previously completed" comes from the snapshot history. The baseline run marks nothing. Each event fires once per transition: lost completion only while the marker is not set, completion regained only while it is set (M2-20). A no-achievement game gets an empty baseline snapshot, so gaining achievements is detected (M2-22).
- The marker can also be set by hand on the game detail page (issue #172), for example for a loss that happened before the app first saw the game. Only a saved game with achievements that is not at 100% and not marked yet can be marked; the time is the moment of marking, and `Game.LostCompletionByHand` records that it was set by hand. It is per profile, creates no message and claims no added achievements (there is no completed snapshot to compare with). It then shows and counts like a detected marker (marker, Home list, Games filter, Next to get), survives refreshes (no lost-completion event fires while it is set), and is cleared the same way: reaching 100% clears it with a "completion regained" message. Only a mark set by hand can be removed by hand; a detected one stays until 100% is regained.
- A refresh log row per refresh: mode, start and end, counts, failed games.
- Nothing in history is ever auto-deleted. There is no history before the first snapshot (R7).
- All profile-owned tables carry `ProfileId` (SteamID64). A global query filter limits queries to the active profile. Tests must prove profiles never leak into each other. Switching profiles never deletes data.
- Global settings, the profile list and the encrypted API key are in non-profile tables of the same database.
- Code stays provider-neutral so SQL Server or Azure SQL is a small change.
- The database path (data root) is configurable and defaults to a folder outside the repo. `*.db`, `*.db-shm` and `*.db-wal` are git-ignored.
- Estimated growth: about 25-30 MB on first run, then about 10-50 KB per day.

### 5.6 Notifications

- A general system: any part of the app can create a message with a type, title, text, timestamp and an optional link to a game. All messages are stored permanently.
- Types: lost completion, completion regained, new achievements, achievements removed, no-achievement game gained achievements, refresh finished, refresh failed.
- Properties include `IsRead`, `ManualAcknowledge` and `AcknowledgedAt`.
- A shown message keeps its line breaks. A new achievements, achievements removed or no-achievement game gained achievements message shows its intro line, at most 5 of the achievements (one per line), "and N more" for the rest, and the "Unlocked X of Y" line, on the Notifications page and in the bell. This is display only: the stored text keeps every achievement.
- The navigation bar has a bell at the top right. It shows the unread count (the Notifications link carries no badge) and opens a popover with the newest messages, newest first, as many as the setting "notifications in the bell" says (default 5, 1 to 20, read each time the popover opens, so a change needs no restart). Each shows type, title, time and its game link as on the Notifications page, and the popover has an "All notifications" link. Opening or closing the popover marks nothing read; interacting with a normal message in it (a click, or its link) marks it read; a manual-acknowledge message stays unread until its Acknowledge button is pressed. The popover closes on a click outside it, on Escape and when the page changes; it works with the keyboard and needs no hand-written JavaScript.
- Opening the Notifications page highlights unread messages as "new". Leaving the page (component disposal) or interacting with a message marks normal messages as read. A message can be marked unread again.
- Messages with `ManualAcknowledge = true` stay unread until the Acknowledge button is pressed, regardless of viewing or interaction. Lost-completion and no-achievement-gained-achievements messages are manual-acknowledge.
- The bell counts unread messages, including unacknowledged ones.
- The lost-completion marker on a game is a separate persistent state; acknowledging a message never removes it. Only regaining 100% does, or, for a mark set by hand, removing it by hand (5.5).

### 5.7 Pages (Blazor, Bootstrap, English UI)

1. **Home (landing page):** profile summary (avatar, name, game count, total achievements, overall completion %, completed games out of all saved games, those without achievements included), list of games currently marked lost completion, recently played games (two-week and total playtime, most played first). The top of the page has two equal columns of the same height, the profile summary on the left and the Refresh panel (buttons with progress and "last full check") on the right; on a narrow window they stack. There is no retry panel and no recent-notifications list on Home (the bell shows the latest messages).
2. **Games:** games with achievements; sort by name, completion %, achievements left, last played, playtime (game cards show total playtime); filters for incomplete, completed, lost completion and ignored (on the ignore list of page 5; the other filters still include those games), and a name search. A separate tab lists no-achievement games. When sorting by last played and no game has such a date, the page says so and why (Steam sent none; it is believed to send them only for the account the key belongs to, not verified).
3. **Game detail:** the total playtime and the per-game refresh button, with "Mark as lost completion" beside it for a game that can be marked by hand, or "Remove the mark" for a mark set by hand (5.5; such a mark says "Marked by hand." instead of what was added), and "Ignore in Next to get" or "Show in Next to get again" (page 5); three cards: completion history (from the snapshots), the 10 rarest unlocked achievements with a count per rarity tier, and the 10 easiest remaining; then all achievements as achievement rows: icon, name, description, locked or unlocked, unlock date and global %. A row is filled as far as its global %, and coloured by its rarity tier. The list has "Hide completed" and "Hide incomplete" check boxes, a search over name and description (never over hidden, locked text), and sorting by rarity (default, most common first), unlock date or name, in either direction. Achievements new since a lost completion stay on top when sorting by rarity or unlock date.
4. **Rarity:** the owner's unlocked achievements ordered by lowest global unlock %, in the same achievement rows as Game detail, each with a link to its game. Rarity tiers (name, percentage and colour, at most 8) come from settings; the default is Legendary under 1%, Epic under 5%, Rare under 20%. What no tier covers is Common and has no colour. Percentages are above 0, at most 100 and all different.
5. **Next to get:** a list of games, not achievements. It shows incomplete games with achievements sorted by completion % from highest to lowest. Completed and no-achievement games never appear, and neither do games on the ignore list: the game detail page adds a game with achievements to it and removes it again (issue #173), and each card on this page has an Ignore button that adds the game, so it leaves the list at once (issue #177). Removing is done on the game detail page only. The list is per profile, survives refreshes and affects this page only (the game stays on Games, Rarity and Home and counts in all stats; Games can filter for ignored games, page 2). Lost-completion games appear and carry the marker. Ties: fewer achievements left, then most recently played. Filters and rule changes are later work.
6. **Notifications:** as in 5.6.
7. **Refresh history:** one row per refresh.
8. **Settings:** numeric settings (see 5.4, daily earliest time and daily on/off, and the number of notifications in the bell, 1 to 20, default 5), the rarity tiers (add, remove, name, percentage, colour picker), "Reset to defaults", page width and games per row (5.8), and the completed mark settings (below). A sidebar switches between Account (API key and profile list with switcher; the key and SteamID forms open in pop-ups, 5.1), Appearance, Refresh, Rarity, Advanced (request settings) and Backup (a "Back up database" action that copies the file to a chosen folder). The result of saving pops up at the bottom of the window and goes away by itself.

The navigation bar has these pages, a profile switcher and the notification bell with the unread count.

Rules:

- Completion % = unlocked divided by total, rounded down to one decimal (99.96% never shows as 100%). A game is completed only when all listed achievements are unlocked.
- A completed game's card (every page that shows game cards) has a glow and, over the card, either a corner sash reading "100%" or a hanging ribbon with a star, drawn by the app in CSS and SVG (no Steam artwork). Other cards have neither. Appearance settings choose the mark (corner sash, the default, or hanging ribbon), the hanging ribbon's size (50 to 200%, default 100) and the glow colour (`#rrggbb`, default `#e0ac2b`), issue #174.
- Settings are stored in the database with defaults from `appsettings.json`, take effect without a restart (read at the start of each refresh), and are validated with `[Range]` and custom attributes.
- Secrets are never part of the settings page beyond "set" or "not set".

### 5.8 UI decoupling (the UI will be tweaked heavily later)

- Components contain no business logic; they call only Core interfaces or thin view-model or query services built on them.
- Page-specific logic lives in view-model services so a page can be redesigned without touching the rest.
- Reusable components (game card, achievement row, progress bar, notification item) take parameters only and do not read each other's state. The header image component also asks a Core interface for a missing image.
- Styling through CSS files and variables; no inline styles.
- Page width and cards per row are settings: the page uses a share of the window (default 75%, 50 to 100), never under 1320 px where the window allows it, and game card grids show at most the chosen number per row (default 5, 3 to 8; fewer when narrow).
- Replacing the UI should cost mainly the Web project. Core, Infrastructure and their tests are reused.

### 5.9 Logging

- Serilog (or built-in logging with a file provider): rolling daily file in the data root, outside the repo and git-ignored, 14 days retention, plus the console in development runs (the exe has none).
- The `key` query parameter is redacted everywhere (HttpClient logging, exception messages). A unit test proves that logged request URLs and thrown exception messages never contain the key.
- Each read of the owned games by a refresh logs three counts of what Steam listed (without games added by a special rule): the games, those with a last-played date, and those with two-week playtime.
- Levels: Information by default, Warning for failed games, Error for aborted refreshes. No logging of notification text or response bodies beyond error status codes.

## 6. Tech stack and architecture

- .NET 10 LTS (`net10.0`). The installed SDK is 11.0.101, with runtimes 10.0.16 and 11.0.1; the 11 SDK builds net10.0 targets.
- Blazor Server (ASP.NET Core, `net10.0`, interactive server rendering without prerendering) with Bootstrap (from its CDN, so styling needs a connection the first time).
- Publishing: `dotnet publish src/ReAchieve.Web -c Release -r win-x64 -o publish` gives the one exe (`ReAchieve.exe`); publishing for a runtime embeds the page's files in it. `dotnet watch --project src/ReAchieve.Web` runs it with hot reload.
- EF Core with SQLite (code-first migrations).
- Typed `HttpClient` with `Microsoft.Extensions.Http.Resilience` or Polly.
- Serilog.
- xUnit v3 (the current `xunit.v3` packages, not the older v2 line). Check current package versions when creating each project; do not rely on memory.
- Nullable reference types and warnings as errors, with `.editorconfig` and a `Directory.Build.props`.

Solution (dependencies point inward):

- `ReAchieve.Core`: domain models, interfaces, snapshot and diff logic, validation attributes. No dependency on EF, HTTP or UI.
- `ReAchieve.Infrastructure`: Steam API client, EF Core `DbContext`, migrations, repositories, Data Protection use.
- `ReAchieve.Web`: the web host, the Blazor components and view models, the hosted refresh service and dependency injection wiring.
- `ReAchieve.Tests`: unit tests for Core (test-first), the Steam client against a fake `HttpMessageHandler`, a few EF Core tests with in-memory SQLite (including profile isolation).

Testing rules: test-first (red, green, refactor) for Core logic. No test calls the real Steam API or needs a key. Blazor components and the database get light coverage.

## 7. Workflow (repository and agents)

- `git init` with a `.gitignore` for .NET and Visual Studio output, `*.db`, `*.db-shm`, `*.db-wal`, `secrets.json`, `.env`, `appsettings.*.local.json`, the data root folder and the Data Protection key ring. Plus `README.md` (how to get a Steam API key, how to run, where data and secrets live), `.editorconfig` and `Directory.Build.props`.
- GitHub repository `ReAchieve`, public since 2026-12-27 (MIT license). It started from a clean copy of the private repository, so older issue and PR numbers refer to that one. The `gh` CLI is already authenticated as the owner's account.
- `main` is always working. All work happens on branches `feature/<name>`, `fix/<name>` or `chore/<name>`; nothing is committed directly to `main`.
- **Planning first (Milestone 0):** turn this spec into GitHub Issues before any code: one GitHub milestone per spec milestone, one issue per task with acceptance criteria and test expectations, and issues for the open risks and open questions. Labels for type, area and priority, and the three model-tier labels from Milestone 0.
- Autonomous loop: the agent takes an issue, branches, implements test-first, opens a PR that references the issue (`Closes #n`), verifies locally (build, tests, package check on an up-to-date branch), and squash-merges its own PR when that passes. Then it deletes the branch and updates local `main`.
- Branch protection on `main`: PR required, no required status check, no human approval required, force-push and direct commits blocked.
- CI: a GitHub Actions workflow that builds and runs the tests on `main` after each merge; it does not block PRs, and a red `main` is fixed first. It uses fake HTTP only and needs no secrets.
- Conventional commits (`feat:`, `fix:`, `test:`, `chore:`).
- **Hard stops** (the agent halts and asks the owner):
  - Local verification or CI on `main` still fails after 3 fix attempts.
  - A diff contains anything that looks like a secret (a 32-character hex string, a SteamID, a key).
  - A change would break a decision in this spec, or needs a new package or design change not in the spec.
- Never print or echo secret values; never commit them; never force-push.

## 8. Milestones

0. **Planning:** repo, `.gitignore`, README, CI workflow, labels, branch protection, and GitHub Issues created from this spec. Labels to create: the model-tier labels `model:strong`, `model:standard` and `model:light` (see `CLAUDE.md`, "Orchestrator"; every issue gets one, and an unlabeled issue counts as `model:standard`), plus labels for type, area and priority.
1. **Skeleton and Steam client:** the four-project solution; configuration and secrets handling (User Secrets and environment variables); Steam client with fake-HTTP tests; key redaction with its test; and a throw-away check against the owner's real account to settle risks R1 to R3.
2. **Data and detection core:** EF Core model with profiles and the query filter, snapshots, diff and event logic (test-first), notifications and the lost-completion marker.
3. **Refresh engine:** hard, soft and per-game refresh, retries, concurrency, the sanity check, the daily hosted service and the refresh log.
4. **Core UI:** app shell, Home, Games, Game detail and Notifications, with progress and the refresh buttons.
5. **Rarity and the rest:** Rarity, Next to get, Refresh history, and lazy loading of schema and global percentages.
6. **Settings and profiles:** the settings page, API key and SteamID forms with encryption and the key test, the profile switcher, and database backup.
7. **Polish:** error and empty states, README, and a pass over the acceptance checklist below.
8. **Later, not v1:** Azure hosting, charts, friend compare, Steam sign-in, a lookup box for other profiles, the hidden-text scrape, icon caching, "Next to get" rules and filters, a free-to-play filter, and a Windows autostart.

## 9. Open risks and questions (each becomes an issue)

- R1 (settled, Milestone 1): the API does not return hidden-achievement descriptions. In the real-account check, `GetSchemaForGame` and `GetPlayerAchievements` returned no text for any of the 24 hidden achievements of one game, so D15 stands. Not verified for unlocked hidden achievements: if the live API does return text for those, show it.
- R2 (settled, Milestone 1): a game without achievements answers `GetPlayerAchievements` with HTTP 400 and the error "Requested app has no stats". For the same game `GetSchemaForGame` returned HTTP 200 with an empty `game` object and `GetGlobalAchievementPercentagesForApp` returned HTTP 403, which is not a bad key. Only one such game was sampled. Also seen (2026-12-17): games the store lists with 0 achievements can answer GetPlayerAchievements with HTTP 500 on every try; see 5.4. The client must still tell "no achievements" apart from a real failure.
- R3 (only lightly sampled): real rate limits may be stricter than documented. 20 calls at concurrency 4 and 250 ms spacing gave no 429 and no rate-limit headers, which says nothing about a full refresh. Concurrency and retries stay configurable.
- R4: A developer renaming an API name, or deleting and re-adding achievements, looks like removed plus new achievements. It is reported as such, not guessed at.
- R5: A profile switching to private makes every game fail. The sanity check and the abort rule cover it.
- R6: Steam can show a game as incomplete for reasons unrelated to a real change (bugs, regional or DLC differences). We report what the API says.
- R7: History can't be rebuilt. A lost or corrupt database means lost history, so the backup action matters; the baseline run marks nothing.
- R8: Package versions (xUnit v3, Serilog, resilience libraries) must be checked at implementation time.
- Settled (issue #85): with a public profile, `GetPlayerAchievements` for one sampled app, which the account does not own, answered HTTP 403 "Profile is not public". Whether an owned or recently removed app can answer like this is not known; 5.4 handles it as one unknown game. Also not verified: what `GetOwnedGames` returns for the owner's own private profile when called with the owner's key; if it still lists the games, the "no achievements could be read" rule of 5.4 is what stops the refresh.
- Settled in Milestone 1: the error shape for games with no stats (see R2); the default address is `http://localhost:5080`, configurable (M1-16 in `docs/DECISIONS.md`).
- Settled (issue #57): `GetPlayerSummaries` is used for the name and avatar only.

## 10. Acceptance checklist for v1

- With fake data, a completed game that gains an achievement produces a lost-completion notification (manual acknowledge), the persistent marker, and a snapshot diff naming the new achievement.
- A game missing from a fetch or failing never produces a lost-completion event.
- The marker clears only on regaining 100%, which also creates a "completion regained" notification (a mark set by hand can also be removed by hand).
- A no-achievement game gaining achievements produces a manual-acknowledge notification.
- Hard, soft and per-game refresh behave as in 5.3; two bulk refreshes cannot run at once.
- The daily catch-up works, with a new day starting at 00:00 local time.
- No secret appears in git, logs, URLs or the page (tested for logs and URLs).
- Profiles are isolated from each other (tested), and switching deletes nothing.
- Settings changes apply without a restart, and invalid values are rejected.
- CI builds and runs all tests with no network access and no secrets.
