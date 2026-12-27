# Real-account check

`tools/ReAchieve.RealAccountCheck` is a throw-away console tool that settles the open risks R1 (hidden achievement text), R2 and the "no stats" question (error shape), and R3 (rate limits) against your real account. It is never run by CI, tests or agents. It prints structural findings only (counts, HTTP statuses, header names, timing) and never your key, SteamID, names, avatars, game titles, app ids or response bodies.

1. Use PowerShell 7 (`pwsh`); `-MaskInput` fails in Windows PowerShell 5.1. Set the key and SteamID without echoing them. Either User Secrets (shared with the app; they are stored in plaintext in `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`, and the key is briefly visible on the command line of the `dotnet` process, so see the cleanup in step 5):

   ```powershell
   $key = Read-Host "Steam API key" -MaskInput
   dotnet user-secrets set "Steam:ApiKey" $key --project src/ReAchieve.Web | Out-Null
   $id = Read-Host "SteamID64" -MaskInput
   dotnet user-secrets set "Steam:SteamId" $id --project src/ReAchieve.Web | Out-Null
   Remove-Variable key, id
   ```

   or environment variables for the current PowerShell window only: `$env:Steam__ApiKey = Read-Host "Steam API key" -MaskInput` and `$env:Steam__SteamId = Read-Host "SteamID64" -MaskInput` (these avoid the secrets file).
2. Pick app ids (the number in the store URL `store.steampowered.com/app/<id>`): one game you own with hidden achievements (`--hidden`), one you own without achievements (`--none`), one ordinary game with achievements (`--normal`), optionally more (`--extra`, repeatable).
3. Run:

   ```powershell
   dotnet run --project tools/ReAchieve.RealAccountCheck -- --hidden 111 --none 222 --normal 333
   ```

   The burst test needs a game with achievements: give `--normal` (or `--hidden`). With only `--none` the burst is skipped and the report says so. Options: `--burst <0-100>` (default 20 extra requests to the `--normal` game), `--concurrency <1-16>` (4), `--spacing-ms <0-5000>` (250), `--attempts <1-5>` (3).
4. Read the output once, then use the "PASTE BACK" section as the result. The counts describe your account, so leave out any line you would rather not share.
5. Cleanup if you used User Secrets and do not want the key kept in plaintext (a development run will read the same secrets later, so enter them again then):

   ```powershell
   dotnet user-secrets remove "Steam:ApiKey" --project src/ReAchieve.Web
   dotnet user-secrets remove "Steam:SteamId" --project src/ReAchieve.Web
   ```

   If you used environment variables, clear them (or close the PowerShell window):

   ```powershell
   Remove-Item Env:Steam__ApiKey, Env:Steam__SteamId
   ```
