# ReAchieve

Know when your 100% Steam games add new achievements, and win them back.

ReAchieve is a local Windows app that shows your Steam achievements in your browser. It detects games that lost 100% completion because the developer added new achievements, shows which ones are new, and keeps the game flagged until you have completed it again. Your data stays on your PC, and your Steam API key is only ever sent to Steam.

Not affiliated with, endorsed by or sponsored by Valve. Steam is a trademark of Valve Corporation.

`SPEC.md` is the authority for what to build. `CLAUDE.md` holds the rules for the coding agents. Work is tracked in GitHub Issues and milestones.

The dashboard reports what the Steam API says. Steam can show a game as incomplete for reasons unrelated to a real change (bugs, regional or DLC differences), and the app does not guess at the cause.

## Get a Steam Web API key

1. Sign in to Steam in a browser and open <https://steamcommunity.com/dev/apikey>.
2. Enter any domain name (for a personal tool, `localhost` is fine) and accept the terms.
3. Copy the 32-character key. Treat it like a password: never paste it into an issue, a commit, a screenshot or a chat.

You also need your SteamID64 (17 digits starting with `7656119`; Steam shows it under Account details) and your profile's **Game details** must be set to **Public** in Steam privacy settings, otherwise the API returns nothing for your games.

## Run

Build the program once (needs the .NET 10 SDK, or a newer one that can build `net10.0`):

```powershell
dotnet publish src/ReAchieve.Web -c Release -r win-x64 -o publish
```

This gives `publish\ReAchieve.exe`. It is self-contained: copy it anywhere and double-click it. No .NET runtime and no other files are needed. It has no window of its own: it shows a trophy icon in the notification area (perhaps behind the `^` arrow on the taskbar), serves the dashboard on `http://localhost:5080` (this machine only) and opens it in your default browser. Double-click the icon to open the dashboard again; right-click it and choose Exit to stop the app. Closing the browser tab does not stop it. Starting the exe again while it runs just opens the browser. The styling (Bootstrap) is loaded from its CDN, so the first start needs a connection.

On first start, enter your SteamID64 (under profiles) and then the API key on the Settings page. The key is tested against Steam, stored encrypted and never shown again. Then press **Hard refresh** on the Home page. The first run of a large library takes a few minutes. While the app runs, a hard refresh also happens once per day.

The environment variables `Steam__ApiKey` and `Steam__SteamId` also work (a key saved in the app overrides them). At startup the app adds a configured SteamID64 to its profile list and selects it if none is selected.

### While developing

`dotnet watch` runs the app with hot reload: Razor and CSS edits show in the browser without a restart. Open `http://localhost:5080` yourself. `dotnet watch`, `dotnet run` and Visual Studio start in Development through `src/ReAchieve.Web/Properties/launchSettings.json`, so User Secrets are read as well (the published exe does not read them; environment variables win over them):

```powershell
dotnet user-secrets set "Steam:ApiKey" "<your key>" --project src/ReAchieve.Web | Out-Null
dotnet user-secrets set "Steam:SteamId" "<your SteamID64>" --project src/ReAchieve.Web | Out-Null
dotnet watch --project src/ReAchieve.Web
```

The `dashboard` entry in `.claude/launch.json` starts it for agents on port 5081 with a temporary data root and no secrets.

## Add a profile

On the Settings page, under profiles, enter a SteamID64. The first profile is selected; switch with the list in the navigation bar. Each profile has its own games, history and notifications, and switching deletes nothing. Adding works without an API key; the name and avatar are then fetched at a later start.

At startup the app creates the data root and the database if they are missing and applies pending migrations. It never deletes or recreates an existing database: if the file cannot be opened or was written by a newer version, the app stops.

## Where data and secrets live

| What | Where | In git? |
|------|-------|---------|
| API key and SteamID (fallback) | User Secrets (`secrets.json` under `%APPDATA%\Microsoft\UserSecrets`) or environment variables | No |
| API key set in the UI | Encrypted in the database with ASP.NET Core Data Protection | No |
| Data Protection key ring | `%LOCALAPPDATA%\ReAchieveData\keys` (`KeyRingPath` setting), protected by Windows DPAPI | No |
| Database (SQLite), logs, backups | Data root (`DataRoot` setting), default `%LOCALAPPDATA%\ReAchieveData` (outside the repo); the database file is `reachieve.db` in its root, logs are in its `logs` folder (14 days kept) | No |
| `appsettings.json` | Repo, embedded in the exe; no secrets (empty placeholders) | Yes |

If you move the database to another machine the stored key cannot be decrypted; enter it again. Use the "Back up database" action in Settings to protect your history (it cannot be rebuilt).

## Back up and restore

Backup: on the Settings page, under "Back up database", choose a folder and press the button. The default is the `backups` folder in the data root; a folder on another drive or a synced folder also survives losing this one. Each backup is a new file, `reachieve-<date>-<time>.db`, and may be taken while the app runs. It holds the whole database but not the Data Protection key ring.

Restore:

1. Close the app (right-click its tray icon, Exit).
2. In the data root, move `reachieve.db` and, if present, `reachieve.db-wal` and `reachieve.db-shm` to another folder. Leaving an old `-wal` file beside the restored database can corrupt it.
3. Copy the backup file into the data root and name it `reachieve.db`.
4. Start the app. A backup from an older version is migrated; one from a newer version is refused and left unchanged.

On another machine or Windows account, a key saved in the UI cannot be decrypted: enter it again.

## Troubleshooting

- **Saving the API key on a fresh setup fails.** The test call uses the selected or configured SteamID; with none it asks for SteamID 0, which has not been checked against real Steam. Add your profile on the Settings page first, then save the key.
- **Wrong key** ("Steam rejected the key", or a "refresh failed" notification): create or copy the key again and save it on the Settings page. A key saved there wins over User Secrets and environment variables. A saved key that cannot be decrypted (another machine or account, lost key ring) counts as not set.
- **Private profile** (the refresh is aborted, or no games appear): in Steam, open your profile's privacy settings and set **Game details** to **Public**, then refresh again. Nothing saved is lost by an aborted refresh.
- **HTTP 429 (too many requests):** requests are retried with a growing delay, and games that still fail are listed as unknown, never as lost completion. Wait a while and refresh again, or lower the concurrency and raise the delay on the Settings page.
- **Suspiciously few games:** a refresh that finds less than half of the known games is aborted (the threshold is on the Settings page). Check the privacy setting.
- **The app could not start:** the message box names the log folder. A port already used by another program is one cause; set the environment variable `Web__ListenUrl` to another loopback address, such as `http://localhost:5090`.
- **More detail:** the log files are in the `logs` folder of the data root.

## Development

- Branches: `feature/<name>`, `fix/<name>`, `chore/<name>`. Nothing is committed directly to `main`.
- One issue per PR, `Closes #n`, conventional commits.
- CI (`build-and-test`) builds and runs all tests on `main` after each merge, with fake HTTP only and no secrets.
- Database migrations: run `dotnet tool restore` once, then for example `dotnet ef migrations add AddSettings --project src/ReAchieve.Infrastructure --startup-project src/ReAchieve.Infrastructure --output-dir Persistence/Migrations`. Change the generated migration file to a file-scoped namespace, or the build fails.
- Profile isolation: open data through `IAppDbContextFactory` (`CreateForActiveProfile` in UI code, `CreateForProfile` in background work). Cross-profile reads only through `IgnoreProfileIsolation()`.
- `docs/DECISIONS.md` holds older choices (no longer updated).
- The first public version was copied from a private repository. Issue and PR numbers in the code, `SPEC.md` and `docs/DECISIONS.md` from before that refer to the private one.

## License

[MIT](LICENSE)
