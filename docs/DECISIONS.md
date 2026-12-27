# Decisions log

Choices made where the spec or an issue could be read two ways, or where an agent had to decide. Newest entries at the bottom. Format: date, issue or PR, choice, alternative, reason.

## 2026-12-15, Milestone 0 (planning)

### M0-1: First commit goes directly to `main`
- Choice: the initial commit on `main` (CLAUDE.md, SPEC.md and scaffolding) was pushed directly.
- Alternative: create an empty `main` and open a PR for the scaffolding.
- Reason: branch protection cannot exist before the repository does and a PR needs a base branch with history. This is the one unavoidable exception to "never commit to main". Branch protection was enabled right afterwards; everything later goes through PRs.

### M0-2: CI skips cleanly until a solution exists
- Choice: the workflow has one job named `build-and-test` that detects a `.sln` or `.slnx` file. If none exists it prints a notice and succeeds without installing .NET. Once a solution exists it restores, builds (Release) and tests.
- Alternative: make the check non-required until Milestone 1, or add a dummy project.
- Reason: the check must be required from day one and must exist (run) on every PR, otherwise protected `main` would block the first PRs. A single always-run job avoids path filters, which would leave the required check pending.

### M0-3: CI uses the .NET 10 SDK
- Choice: `actions/setup-dotnet` with `10.0.x`, not the owner's local SDK 11.
- Alternative: use 11.x.
- Reason: the project targets `net10.0` (LTS) and CI should prove it builds with the matching SDK. If SDK 10 cannot build something the 11 SDK can, the CI failure is a useful signal.

### M0-4: Branch protection without admin enforcement
- Choice: `enforce_admins` is on, no required approvals, no required reviews, required status check `build-and-test` (strict off), force-push and deletion blocked. Squash merge only, merged branches auto-deleted. `enforce_admins` on means the owner cannot push directly either.
- Reason: the owner is the only collaborator and the spec asks for no human approval; the agent merges its own PR.

### M0-5: Issue granularity and numbering
- Choice: one issue per task, sized for one PR; spec milestones 0 to 7 are GitHub milestones named `M0 Planning` ... `M7 Polish`. Milestone 8 ("Later, not v1") is not a GitHub milestone; its items are one issue each with the label `priority:later` under no milestone.
- Alternative: create an M8 milestone.
- Reason: the task asked for milestones 0 to 7 only. Later items are still tracked so they are not lost.
- Risks R1 to R8 and the open questions from spec section 9 are issues labelled `type:risk` / `type:question`, attached to the milestone where they are resolved.

### M0-6: Labels
- Choice: `model:strong|standard|light`; `type:feature|bug|chore|test|docs|risk|question`; `area:core|infrastructure|web|tests|ci|docs|repo`; `priority:high|medium|low|later`.
- Reason: covers the spec's "type, area and priority" and the three model tiers.

### M0-7: Data root and key ring ignored by pattern
- Choice: `.gitignore` ignores `/data/`, `/Data/`, `DataProtection-Keys/` and similar. The real data root and key ring default to `%LOCALAPPDATA%` outside the repo (SPEC 5.1, 5.5); the patterns are a safety net in case someone points them into the repo.

### M0-8: Workflow file pushed as a second direct commit, before protection
- Choice: the first commit on `main` omitted `.github/workflows/ci.yml` because the `gh` token lacked the `workflow` scope and GitHub refused the push. After the owner re-authorized `gh`, the workflow is pushed directly to `main` as a second and last direct commit, and only then is branch protection enabled.
- Alternative: enable protection first and ship the workflow through a PR.
- Reason: a PR cannot satisfy a required check that does not exist yet on `main`; the ordering avoids a deadlock. Nobody else has write access. Same one-time exception as M0-1.

## 2026-12-15, Milestone 1 (issue #1, solution skeleton)

### M1-1: Solution file is `.slnx` at the repository root
- Choice: `ReAchieve.slnx` at the root, listing `src/` and `tests/` projects in solution folders.
- Alternative: classic `.sln`. The SDK 11 `dotnet new sln` creates `.slnx`; `dotnet sln add` did not write the projects into it on this machine, so the file was written by hand.
- Reason: the spec allows either. CI detects both and `dotnet restore/build/test` accept a `.slnx` path.

### M1-2: MTP test runner opted in through `global.json`
- Choice: root `global.json` sets `"test": { "runner": "Microsoft.Testing.Platform" }`. The test project references `xunit.v3` 4.0.4 and is an `Exe`.
- Alternative: `TestingPlatformDotnetTestSupport` or `UseMicrosoftTestingPlatformRunner` in the project file.
- Reason: with the .NET 10+ SDK, `dotnet test` otherwise fails with "Testing with VSTest target is no longer supported". The global.json setting is the path that error message points to. The project-level properties did not fix it.

### M1-3: Bootstrap loaded from jsDelivr with SRI, not vendored
- Choice: `App.razor` links Bootstrap 5.3.9 `bootstrap.min.css` from `cdn.jsdelivr.net` with an `integrity` (sha384) attribute and `crossorigin`.
- Alternative: vendor the CSS into `wwwroot/lib` or use LibMan.
- Reason: no NuGet package is needed (so no new package hard stop), no 230 KB vendored file in git, and the SRI hash pins the exact file. The owner runs locally; a later issue can vendor it if offline use matters.

### M1-4: Minimal Blazor Web App instead of the `blazorserver` templates
- Choice: the Web project is written by hand for interactive server rendering (`AddRazorComponents` with `InteractiveServer`): `App.razor`, `Routes.razor`, `_Imports.razor` and one placeholder `Home` page at `/`. No sample pages, weather data, or `appsettings` files.
- Alternative: scaffold with `dotnet new blazorserver`.
- Reason: the installed `blazorserver` and `blazorserver-empty` templates target net7.0 and ship sample pages and a `_Host.cshtml` setup. The issue says no application logic yet. The project's `Directory.Build.props` sets net10.0 for all projects.

### M1-5: Target framework comes only from `Directory.Build.props`
- Choice: the project files do not set `TargetFramework`, `Nullable` or `ImplicitUsings`; they inherit them from `Directory.Build.props`.
- Alternative: keep the template's per-project values.
- Reason: a single source of truth for net10.0 and warnings-as-errors.

### M1-6: Validation attributes accept null and empty, reject whitespace and non-strings
- Choice: `[SteamId64]` and `[SteamApiKey]` treat `null` and `""` as valid (left to `[Required]`). Any other non-conforming value is invalid, including whitespace-only, padded, or non-ASCII digit strings, and non-string values. No trimming. Only ASCII `0-9`, `a-f`, `A-F` count.
- Alternative: reject null/empty in the attributes, or trim before checking.
- Reason: standard DataAnnotations convention, so each attribute does one job. Silent trimming would make the stored value differ from the validated one. Error messages use only the member name, never the value.

### M1-7: Empty means "not set" and falls through; a malformed non-empty value is "invalid" and does not
- Choice: a source returning null or `""` is "not set here" and the resolver tries the next source (so the empty `appsettings.json` placeholders never mask User Secrets or environment variables). A non-empty value that fails the format check (including whitespace-only) is reported as `Invalid` and does not fall through. If every source is null or empty the result is `NotSet`.
- Alternative: treat empty as `Invalid`, or fall through on invalid values too.
- Reason: the issue asks for "not set" to differ from "invalid"; empty placeholders are the normal unset state per SPEC 5.1. Falling through on a broken higher-priority value would silently use an older key.

### M1-8: Resolver lives in Core, behind an `ISteamSecretSource` abstraction
- Choice: `SteamCredentialResolver` and the source interfaces are in Core (no dependencies, uses the existing validation attributes); the `IConfiguration`-based source, `SteamOptions` and the DI registration are in Infrastructure. `IStoredSteamSecretSource` is the named extension point for the UI-stored key; `NullStoredSteamSecretSource` is registered first and never has a value until the Settings milestone.
- Alternative: put the whole resolver in Infrastructure on `IConfiguration`.
- Reason: keeps Core free of configuration packages and makes the resolver unit-testable without configuration; priority order is just source order.

### M1-9: Two Microsoft abstractions packages added to Infrastructure
- Choice: `Microsoft.Extensions.Configuration.Abstractions` and `Microsoft.Extensions.DependencyInjection.Abstractions`, version 10.0.16 (latest 10.0.x on nuget.org, matching the .NET 10 target; 11.x skipped).
- Alternative: a `FrameworkReference` to `Microsoft.AspNetCore.App` in Infrastructure.
- Reason: smaller surface; both are first-party packages needed for the issue and implied by the spec's layering.

### M1-10: GetOwnedGames result shape, private-profile detection and error types
- Choice: `ISteamApiClient.GetOwnedGamesAsync` returns `IReadOnlyList<OwnedGame>` (app id, name, playtime as `TimeSpan`, last played as nullable `DateTimeOffset`, null when Steam reports 0). Failures are exceptions in Core: `SteamAuthorizationException` (missing key, HTTP 401/403), `SteamPrivateProfileException`, and base `SteamApiException` (other HTTP errors, timeouts, network, unreadable JSON). A private profile is detected as a `response` object with neither `game_count` nor `games`; an empty library has `game_count: 0`. Exception messages are fixed text with no URL and no inner exception.
- Alternative: a result type instead of exceptions; or treating an empty `response` as an empty library.
- Reason: the refresh engine aborts on authorization and private-profile failures (SPEC 5.4), which maps naturally to catchable types. This private-profile shape is the documented Steam behaviour, not verified against a live account (that is issue #10). No inner exception avoids leaking the key until the redaction issue adds proofs.

### M1-11: `Microsoft.Extensions.Http` 10.0.16 added; retry deferred
- Choice: added `Microsoft.Extensions.Http` (needed for `AddHttpClient<T>` typed clients). Base address and timeout are in `SteamApiOptions` (defaults `https://api.steampowered.com/`, 30 s), passed to `AddSteamApiClient`. The client is not yet registered in `Program.cs` and has no retry/resilience handler.
- Alternative: add `Microsoft.Extensions.Http.Resilience` now.
- Reason: retries are SPEC 5.4 work outside this issue; the resilience package builds on the same base package.

### M1-12: GetPlayerAchievements result type, no-stats mapping and in-client retry (issue #5)
- Choice: `GetPlayerAchievementsAsync` returns the sealed hierarchy `AchievementsResult` with four cases: `Achievements(list)`, `NoAchievements`, `Failed(reason, status)` and `AuthorizationFailed` (HTTP 401/403 or missing key; the separate "abort refresh" outcome). Per-game problems never throw. `NoAchievements` is produced only by a positive signal: an empty or missing `achievements` array with `success: true`, or `playerstats.error` containing "no stats" (case-insensitive, any HTTP status, documented shape is HTTP 400 "Requested app has no stats"). Everything else (other error text, other 4xx, `success` not true, malformed or incomplete JSON, network, timeout, 429/5xx after retries) is `Failed`. A single entry without `apiname` makes the whole game `Failed` rather than returning partial data. All of this is in one documented table in `SteamApiClient.ClassifyAchievementsResponse`; the marker is the constant `NoStatsMarker`. The shape is unverified (R2, #56) and is to be checked in #10.
- Alternative: throw exceptions like `GetOwnedGamesAsync`; or treat 403 with "Profile is not public" as a private-profile outcome.
- Reason: a result type makes it impossible to forget the failed case and keeps `Failed` distinct from `NoAchievements` (D6). 403 is treated as authorization per the issue; a private profile is already caught by `GetOwnedGames`, which runs first in a refresh.
- Related: retry for 429/5xx (max 3 attempts, exponential backoff from 1 s, honouring `Retry-After`, each wait capped at 60 s) is a small loop in the client driven by `SteamRetryOptions` (injectable delay for tests), used only by the achievements call. Alternative was `Microsoft.Extensions.Http.Resilience`; that package is not added so no new dependency is introduced here, and the settings issue can wire the configurable values into `SteamRetryOptions`. `GetOwnedGamesAsync` is unchanged (no retry). Network errors and timeouts are not retried (SPEC 5.4 names only 429/5xx).

### M1-13: HTTP resilience via `Microsoft.Extensions.Http.Resilience`; the in-client retry loop is removed (issue #7)
- Choice: package `Microsoft.Extensions.Http.Resilience` 10.11.1 (latest 10.x on nuget.org, targets net10.0, brings Polly.Core; 11.x skipped to stay on the .NET 10 line). The Steam `HttpClient` gets one pipeline (`SteamResiliencePipeline`), outermost to innermost: concurrency limiter, request spacing, retry, per-attempt timeout. The hand-written loop and `SteamRetryOptions` from #5 (M1-12) are deleted; `SteamApiClient` now simply classifies the final response (an exhausted 429/5xx arrives as the last response and maps to `Failed`/`SteamApiException` as before). `GetOwnedGamesAsync` now gets retries too.
- Retry: 429, 5xx, 408, `HttpRequestException` and attempt timeouts; never 401/403 or other 4xx. Exponential backoff from `BaseDelay` (doubling, no jitter, so waits are predictable), `Retry-After` (seconds or date) honoured, every wait capped at `MaxDelay` (60 s). Default 3 attempts total. This extends M1-12, which did not retry network errors or timeouts; SPEC 5.4 and the issue list transient network errors.
- Options: `SteamResilienceOptions` (`MaxAttempts`, `BaseDelay`, `MaxDelay`, `MaxConcurrency` default 4, `RequestSpacing` default 250 ms) are read through `IOptionsMonitor`; the pipeline uses `EnableReloads`, so a change applies to the next request without restart. Out-of-range values are clamped, not rejected. `AddSteamApiClient(options, configureResilience)` now returns `IHttpClientBuilder`.
- Concurrency and spacing: a request keeps its concurrency slot while it is retried and for `RequestSpacing` afterwards. The HTTP layer does not know about "batches", so "short delay between batches" is implemented as a pause after each request inside its slot (with 4 slots, roughly one batch of 4 per spacing interval). Alternative: expose a batch delay value for the refresh engine to apply itself. Reason: it enforces the rate limit in one place regardless of caller.
- Timeout: `HttpClient.Timeout` is now infinite and `SteamApiOptions.Timeout` (30 s) is applied per attempt inside the pipeline; otherwise the client-wide timeout would cut retries and backoff short. Polly allows 10 ms to 1 day; values are clamped.
- Tests: real pipeline, fake primary handler, and a `TimeProvider` whose timers fire immediately and record the requested wait (no sleeping). Attempt-timeout timers (ten hours or more in the test host) never fire. The #5 tests were adapted to this host and keep their guarantees (401/403 not retried, no key in results, same backoff values); new tests cover concurrency cap, configurability, reload, spacing, Retry-After as date and network-error retries.

### M1-14: Serilog setup and secret redaction design (issue #8)
- Choice: packages `Serilog` 4.4.2, `Serilog.Sinks.File` 8.0.0, `Serilog.Sinks.Console` 6.1.2 and `Serilog.Extensions.Logging` 10.0.0 (latest on nuget.org; the Extensions.Logging 10.x line is used so Microsoft.Extensions stays on 10; `Serilog.AspNetCore` is not needed). They are added to Infrastructure only. `AddAppLogging(dataRoot)` is wired in `Program.cs`: console plus `{dataRoot}/logs/reachieve-YYYYMMDD.log`, daily rolling, 14 files kept, Information default, `Microsoft.AspNetCore` at Warning. The data root is `DataRoot.Resolve`: the `DataRoot` setting (placeholder in `appsettings.json`), default `%LOCALAPPDATA%\ReAchieveData`.
- Redaction has three layers, one rule (`SecretRedactor` in Core, no dependencies): (1) the framework's own HttpClient request logging is removed (`RemoveAllLoggers`) and replaced by `SteamRequestLoggingHandler`, which logs method, redacted URL, status code and duration only (never bodies or headers; success at Debug, error status at Warning); (2) `SteamApiException` redacts its message in its constructor, and the logging handler rethrows transport `HttpRequestException`s with a redacted message and no inner exception, so the retry telemetry and callers see clean text; (3) `RedactingLogEventSink` sits in front of the console and file sinks and redacts the template, every property (nested too) and exception text of any event, as a safety net.
- Redacted parameters: `key` and also `steamid`. Alternative: only `key`, as the issue text says. Reason: SPEC 5.1 says no SteamID in logs, and the SteamID is in the same query string, so redacting both is the same one-line rule. The SteamID is therefore never logged at any level; when a profile needs to be named in a log line later, use its internal profile id or the profile name, not the SteamID64.
- Handler position: innermost (inside the resilience pipeline), so each attempt is logged and the sanitised exception is what Polly sees. Alternative: outermost, one line per call. Reason: Polly's retry telemetry logs the exception it caught; sanitising before it reaches Polly keeps even that event clean without relying on the safety net. The proof tests read the raw sink with no safety net in front, so they prove the pipeline itself.
- Alternative for the safety net: a Serilog destructuring policy or enricher. Reason for a wrapping sink: only a sink sees (and can replace) the rendered template, all properties and the exception together.
- Not covered by design: values that are the key but not in a `key=` parameter (for example a key logged on its own). Nothing logs the key itself; the Core resolver and client never log it.
- Review follow-ups (PR #79): `steamids` (plural, for GetPlayerSummaries) is redacted too, as are HTML-escaped (`&amp;key=`) and percent-encoded (`%3Fkey%3D`, nested URL) forms. The logging handler now sanitises any exception type whose text carries a secret (rethrown as `HttpRequestException` with a redacted message, no inner), cancellation excepted. Retention is time based (`retainedFileTimeLimit` 14 days, no file-count cap) so it is really 14 days. A relative `DataRoot` is resolved under the default `%LOCALAPPDATA%` folder, never the working directory, and cannot climb out of it (it falls back to the default). Not handled, by design: JSON-style (`"key":"..."`) and space-separated forms, since nothing logs bodies.

### M1-15: GetPlayerSummaries, GetSchemaForGame and global percentages (issue #6)
- Choice: `GetPlayerSummaryAsync(steamId)` throws like `GetOwnedGamesAsync` (profile-level call; returns null for an empty player list). `GetSchemaForGameAsync` and `GetGlobalAchievementPercentagesAsync` are per-game and never throw (except cancellation): they return `SteamResult<T>` = Success / NotFound / Failed / AuthorizationFailed, the same split as `AchievementsResult`. NotFound only from a positive signal (a well-formed response with no game content or an empty list); unreadable JSON or a non-array list is Failed. Alternative: exceptions for all three. Reason: a refresh loop calls the per-game ones in bulk and a failure must never look like "no data".
- Choice: the global percentages endpoint sends no key (it is public), so it works without a key and a 401/403 there is a plain `Failed`, not `AuthorizationFailed` (which would wrongly abort a refresh). Alternative: send the key like the others. Reason: needlessly sending a secret has only downside; "same key handling" is kept for the two calls that need it. The raw `SecretRedactor` rule already covers `steamids` and `key`.
- Choice: `percent` accepts a JSON number or a numeric string (the API has returned both historically). Hidden achievements keep `Hidden = true` and whatever description the API returns (null if absent); a missing `displayName` falls back to the API name.
- All three response shapes are documented from memory of the Steam Web API and UNVERIFIED; they are checked against the real API in #10 (R1, R2).

### M1-16: Listen address, configure page and the "is configured" decision (issue #9)
- Choice: the default address stays `http://localhost:5080` (open question #58 settled: spec default kept, configurable with `Web:ListenUrl`). Accepted values are plain HTTP to `localhost`, `127.0.0.1` or `[::1]` (or another loopback IP literal) with an explicit port and no path. Kestrel binds exactly that: `localhost` to both IPv4 and IPv6 loopback. Wildcards (`0.0.0.0`, `[::]`, `*`, `+`), LAN or public addresses, other host names, HTTPS, user info and a missing or out-of-range port stop the app at startup with an error that names the setting, never the value.
- Alternative: ignore a non-loopback value and fall back to the default with a warning.
- Reason: a network-facing setting that silently differs from what the owner typed is worse than a clear startup failure.
- Choice: "is configured" is decided by `SetupStatusService` (Web): configured means the API key resolves to `Valid` through `ISteamCredentialResolver`. `NotSet` and `Invalid` are both "not configured". The service exposes the status only, never the value. The landing page `/` redirects to `/configure` (a stub page) when not configured; the app starts and does not crash.
- Alternative: decide inside the Home component and show the page there.
- Reason: the decision is testable without a component (SPEC 5.8); the redirect is a single middleware line in the composition root.
- Not verified: the `ASPNETCORE_URLS` environment variable is not checked by the app. Whether it can add a listener next to `Web:ListenUrl` was not tested here. The owner sets it; a later issue can check it if wanted.
- Not registered yet: `AddSteamApiClient` is still not wired in `Program.cs`, because nothing consumes it until the refresh work.

### M1-17: Real-account check tool (issue #10, tool only)
- Choice: a fifth project, `tools/ReAchieve.RealAccountCheck` (console, in the solution under a `/tools/` folder), instead of a git-ignored script. It references Core and Infrastructure and runs the real `ISteamApiClient`, credential resolver and resilience pipeline. The test project references it to unit test the formatter, scrubber, argument parser and a full run against a fake handler. Alternative: a git-ignored script or a test marked "manual". Reason: a tracked project is reviewed, compiled with warnings as errors and tested, and it exercises the real code paths; it is only built by CI, never started (nothing runs it, it has no tests that start it, and `IsTestProject` is false). The four-project layout of SPEC 6 is unchanged for the application itself; the tool is clearly outside `src/`.
- Choice: packages `Microsoft.Extensions.Configuration.UserSecrets` and `Microsoft.Extensions.Configuration.EnvironmentVariables` 10.0.16 (latest stable of the 10.0 line, matching the other Microsoft.Extensions packages; 11.x is the next major). The tool shares the Web project's User Secrets id, so the owner sets the key once for both. Alternative: `Microsoft.Extensions.Hosting`. Reason: smaller.
- Choice: observation by a `DelegatingHandler` placed innermost, after the resilience pipeline, so each retry attempt (including each 429) is seen. It buffers the body so the client still parses it, and keeps only status, timing, header names and values (filtered later), JSON property names two levels deep (the "shape") and the value of an `error` property. Alternative: raw `HttpClient` calls in the tool. Reason: the check must test what the application will do.
- Choice: output safety has four layers: (1) the model holds counts and fixed words; (2) the formatter prints header values only for `Retry-After`, `X-RateLimit*`, `RateLimit*` and `X-eresult` and only if they look numeric or date-like, prints an error text only if it is short, letters and basic punctuation, free of digits and markup, and not changed by the scrubber, otherwise just a fixed classification (`no-stats`, `private-profile`, `not-found`, `access`, `other`); (3) `OutputScrubber` removes the resolved key and SteamID in raw, percent, HTML, base64, base64url and hex forms; (4) it also removes anything shaped like a key (32 hex) or a SteamID64. App ids are printed as roles (`hidden`, `none`, `normal`, `extra-N`), never as numbers. Error messages of the tool name arguments, never their values; exceptions print the type name only.
- Known limit: an error text of plain words that happens to be a person's name would pass the shape test. Steam error strings are fixed phrases, and the output says to read it once before pasting.

### M1-18: Package versions recorded and audit check in CI (issues #11, #55, R8)
- Date: 2026-12-15. Checked with the local SDK 11.0.101 against the NuGet source `api.nuget.org`: `dotnet list ReAchieve.slnx package --deprecated`, `--vulnerable --include-transitive` and `--outdated --include-transitive`. Result: no deprecated and no vulnerable packages in any project (Core, Infrastructure, Web, Tests, RealAccountCheck). No package was changed by this audit.
- Versions in use (direct, by project):
  - Infrastructure: `Microsoft.Extensions.Configuration.Abstractions` 10.0.16, `Microsoft.Extensions.DependencyInjection.Abstractions` 10.0.16, `Microsoft.Extensions.Http` 10.0.16, `Microsoft.Extensions.Http.Resilience` 10.11.1, `Microsoft.Extensions.Logging.Abstractions` 10.0.16, `Serilog` 4.4.2, `Serilog.Extensions.Logging` 10.0.0, `Serilog.Sinks.Console` 6.1.2, `Serilog.Sinks.File` 8.0.0.
  - Web: no direct NuGet package; `Microsoft.AspNetCore.App` is the framework reference (10.0.16, implicit).
  - Tests: `xunit.v3` 4.0.4 (the v3 line, not v2).
  - Tools (RealAccountCheck): `Microsoft.Extensions.Configuration.EnvironmentVariables` 10.0.16, `Microsoft.Extensions.Configuration.UserSecrets` 10.0.16.
  - Notable transitive versions (not chosen directly): `Polly.Core`, `Polly.Extensions`, `Polly.RateLimiting` 8.4.2 (pulled by Http.Resilience 10.11.1), `System.Threading.RateLimiting` 8.0.0, Microsoft.Extensions.Resilience/Telemetry family 10.11.1, `xunit.v3.*` and `Microsoft.Testing.Platform` 2.5.3 (from xunit.v3 4.0.4).
- Outdated, kept on purpose: the newest versions of most Microsoft.Extensions packages, `Serilog.Extensions.Logging` 11.0.1 and `Microsoft.Extensions.Http.Resilience` 11.1.0 are the .NET 11 line; the project targets `net10.0`, so they are not used (same reasoning as M1-13, M1-14, M1-17). Transitive Polly 8.9.1 and `Microsoft.ApplicationInsights` 3.2.0 (test project only, from telemetry packages) are not forced: upgrading them would mean adding direct references that change the dependency graph. No finding either way; revisit if a finding appears.
- Choice: CI step "Check packages for vulnerabilities and deprecation" in the existing `build-and-test` job, right after restore. It runs `dotnet list … package --vulnerable --include-transitive` and `--deprecated`, and fails only if the output contains the SDK's own phrases "has the following vulnerable packages" or "has the following deprecated packages" (phrases confirmed in the SDK's NuGet.CommandLine.XPlat.dll). The job name is unchanged. Alternative: `NuGetAudit` build properties or a manual README check. Reason: the dotnet command is cheap and reuses the restore; the grep ignores exit codes, so a network failure cannot fail the required check. Limit: while offline the step finds nothing and passes; this is accepted because the check runs in CI, which has network access.
- Alternative considered and not used: fail on the exit code of `dotnet list`. Not verified whether its exit code signals findings on this SDK, so the step reads the output text instead.
- Re-run: every package change should re-run the same three `dotnet list` commands; CI enforces the vulnerable and deprecated part on every PR.

### M1-19: Real-account check results and Milestone 1 close-out (issues #10, #48, #49, #50, #56, #58)
- Date: 2026-12-15. The owner ran the real-account check; the findings are in the issue comments.
- R1: hidden descriptions are not returned (24 hidden of 63 in one game; neither `GetSchemaForGame` nor `GetPlayerAchievements`). D15 stands. Not verified for unlocked hidden achievements.
- R2 and #56: a game without achievements answers `GetPlayerAchievements` with HTTP 400 "Requested app has no stats", which the client already maps to no-achievements. One game sampled. Its global percentages call returned HTTP 403, which is not a bad key.
- R3: 20 calls at concurrency 4 and 250 ms spacing all returned 200, with no 429, `Retry-After` or rate-limit headers. Choice: keep the defaults. Alternative: lower or raise them. Reason: the sample is too small to justify either; they stay configurable.
- #58: the default address `http://localhost:5080` is settled (M1-16). Collisions with other local tools were not separately checked; `Web:ListenUrl` covers that case.
- Choice: close #48 although the game detail view-model does not exist yet. Alternative: keep it open until Milestone 4. Reason: the finding is recorded and SPEC 5.2 states the behaviour the view-model must implement.
- Open: issue #85 (a 403 "Profile is not public" for a single app would abort the whole refresh).

## 2026-12-15, Milestone 2 (issue #15, profile isolation)

### M2-1: Every data scope is bound to one profile for its lifetime
- Choice: `AppDbContext` takes its profile at construction and keeps it (`ProfileId`, or null for none). It is created only through `IAppDbContextFactory`: `CreateForActiveProfile()` for UI code (takes the profile selected right now), `CreateForProfile(id)` for background work such as a refresh (the "explicit profile scope"; ignores the UI selection), `CreateWithoutProfile()` for non-profile data and migrations (profile-owned queries return nothing, profile-owned writes throw). Switching the active profile (`ActiveProfileState.Switch`) only affects contexts created afterwards and never deletes or changes data.
- Alternative: one scoped context whose filter reads the current UI selection on every query.
- Reason: a refresh that runs while the owner switches profiles can never start reading or writing the other profile half-way, and Blazor Server work should use short-lived contexts from a factory anyway.

### M2-2: Reads filtered by a named EF Core 10 query filter, with one named opt-out
- Choice: every `IProfileOwned` entity gets the named filter `ProfileIsolation` (`ProfileId == context.ProfileId`). The only way around it is the extension `IgnoreProfileIsolation()` in `ProfileIsolation.cs`, which removes only that filter. A test fails if `IgnoreQueryFilters` appears anywhere else under `src/`. A test also checks that every entity with a `ProfileId` is `IProfileOwned` and filtered, and that no other entity has a filter (so the settings and encrypted-key tables added later are unfiltered by construction).
- Alternative: anonymous filter and plain `IgnoreQueryFilters()` calls.
- Reason: the issue asks for an explicit, named opt-out; a named filter means a future second filter (for example soft delete) is not switched off by accident.

### M2-3: Writes are stamped and checked in `SaveChanges`; the database enforces child ownership
- Choice: on save, a new profile-owned row with an empty `ProfileId` is stamped with the context's profile. A new row naming another profile, a change or delete of another profile's row (reachable only through the opt-out), a change of a row's `ProfileId`, or any profile-owned write from a context without a profile throws `ProfileIsolationException` and nothing is saved. Achievements and snapshots reference their game by the composite key (ProfileId, AppId), so the database itself refuses a child pointing at another profile's game. Messages never contain a profile id.
- Alternative: require every caller to set `ProfileId` explicitly.
- Reason: stamping removes a whole class of mistakes; explicit values are still allowed but must match.

### M2-4: `ProfileId` is the SteamID64 as a string; entities live in Core, mapping in Infrastructure
- Choice: `ProfileId` is a `string` (max 17), the primary key of the `Profiles` table and a required column on every profile-owned table (SPEC D10, issue #12). The entity classes (`Profile`, `Game`, `GameAchievement`, `GameSnapshot`, `Notification`, `RefreshLog`, and the enums `NotificationType`, `RefreshMode`, `RefreshOutcome`) are plain classes in `ReAchieve.Core.Domain`; `IActiveProfile` is in `Core.Profiles`. All EF mapping is fluent, in Infrastructure; Core has no package reference. Enums are stored by name. `DateTime` values are read back as UTC.
- Alternative: a `long` id, or separate persistence classes in Infrastructure.
- Reason: issue #12 asks for the SteamID64 string and models in Core; it matches the `[SteamId64]` attribute and the Steam client's signatures.

### M2-5: Scope of this PR versus issues #12, #14, #20, #41 and #43
- Choice: this PR creates the DbContext, the profile list and the five profile-owned tables of SPEC 5.5 and 5.6 (fields from the spec; the snapshot API-name format and the failed-games format are left as plain strings for #16/#18 and #25), the initial migration and the database location (`reachieve.db` directly in the data root). It does not add the settings or encrypted-key tables (#20, #41 add them with their own migrations), does not create the folder or migrate at startup (#14), and keeps the active profile selection in memory (persisting it is #43). Deleting rows is `Restrict` everywhere, since history is never auto-deleted.
- Alternative: create every table of #14 now.
- Reason: designing settings and key storage belongs to their issues; the model test above already guarantees those tables will be unfiltered.

### M2-6: `dotnet-ef` as a local tool; migration files use a file-scoped namespace
- Choice: `dotnet-tools.json` at the root pins `dotnet-ef` 10.0.16; packages `Microsoft.EntityFrameworkCore.Sqlite` and `Microsoft.EntityFrameworkCore.Design` (private assets) 10.0.16, the latest 10.0.x on nuget.org, no vulnerable or deprecated findings. Migrations live in `Infrastructure/Persistence/Migrations`, built through a design-time factory that never opens a real database. The generated migration file was changed by hand to a file-scoped namespace, because the repo's style rule (IDE0161, warnings as errors) applies to it; the designer and snapshot files are marked auto-generated and are left as generated. README has the command.
- Alternative: mark the migrations folder as generated code in `.editorconfig`.
- Reason: that would switch off analyzers for hand-checked code and comes close to suppressing a warning to pass the build.

### M2-7: Review follow-ups on PR #88 (detached writes, bulk updates, filter-free reads, local times)
- Choice (finding 1): `ProfileId` is an EF concurrency token on every profile-owned entity, so each UPDATE and DELETE also has `WHERE ProfileId = <this profile>`. A detached `Update`/`Remove` with the id of another profile's row matches nothing; the save is rolled back and the `DbUpdateConcurrencyException` is rethrown as `ProfileIsolationException`, so no caller treats it as a conflict to "reload and retry". A detached entity may leave `ProfileId` empty (it means "this profile"), except `Game`, where `ProfileId` is part of a key and must be set. `SaveChanges` never writes `ProfileId` in an UPDATE. No schema change; the initial migration was regenerated (still one migration, `InitialCreate`).
- Alternative: compare against database values before saving. Reason: one extra query per row, and the token makes the database do the check atomically.
- Choice (finding 2): a command interceptor, `ProfileIdUpdateGuard`, refuses any SQL UPDATE whose SET clause assigns `ProfileId` (SQLite and SQL Server quoting), so `ExecuteUpdate` cannot move rows to another profile. Alternative: a source-scan test. Reason: the interceptor prevents it at run time for every path, including future code.
- Choice (finding 3): `GetDatabaseValues`/`Reload` (which ignore query filters) and raw SQL (`ExecuteSql*`, `SqlQuery*`) are not prevented at run time; this is a documented limit in `AppDbContext`, and a source-scan test fails if any of them appears under `src/` (`.cs`, `.razor`, `.cshtml`). To re-read a row, query it again through its `DbSet`. Alternative: wrap or override these EF calls. Reason: EF offers no hook for them, and finding 1's fix removes the main reason to call them (concurrency handling).
- Choice (nits 4 and 5): a `DateTime` of kind `Local` is converted to UTC on write (unspecified is taken as UTC); the opt-out scan also covers `.razor` and `.cshtml` files.

## 2026-12-15, issue #12 (Core event types and store interfaces)

### M2-8: Events are a closed record hierarchy in `Core.Detection`, without a profile id
- Choice: `DetectionEvent` has five cases (lost completion, completion regained, new achievements, achievements removed, no-achievement game gained achievements), each with app id, game name and the total and unlocked counts after the change; the last three also list `EventAchievement` (API name and, when known, display name, description and global %). Events carry no `ProfileId` and no timestamp.
- Alternative: one event class with a type enum and optional fields.
- Reason: callers must handle each case, as with `AchievementsResult`; the profile is that of the compared game, and the notification gets its own timestamp.

### M2-9: Only two store interfaces, and every call names its profile
- Choice: `Core.Stores` has `IGameStore` (read a game with its latest snapshot and "was ever completed"; save one game's result in one transaction) and `INotificationStore` (the operations of issue #19). Every method takes the `profileId`, so an implementation opens `CreateForProfile` per call (M2-1). No interface yet for the refresh log (#25), settings (#20) or the profile list (#43). #16 to #19 may adjust these if the implementation shows a need.
- Alternative: stores bound to a profile through a store factory, or interfaces for every table now.
- Reason: an explicit argument cannot silently pick up the UI's selection during a background refresh, and interfaces for later issues would be guesses.

## 2026-12-15, issue #14 (startup migration)

### M2-10: Migrate at startup, forward only; refuse a database from a newer version
- Choice: `DatabaseInitializer` creates the data root and applies pending migrations before the app listens. `Migrate` is called only when something is pending. An existing file is never deleted, recreated or downgraded: an unreadable file, or one whose history holds a migration this build does not know, stops startup.
- Alternative: always call `Migrate`, and ignore unknown history entries.
- Reason: a lost database means lost history (SPEC 5.5, R7); older code writing to a newer schema risks damaging it, and skipping `Migrate` when up to date avoids taking EF's migration lock on every start. No automatic backup before migrating (not in the spec); raised as a follow-up issue.

### M2-11: The snapshot API-name set serialization belongs to #16
- Choice: #14 keeps `GameSnapshot.ApiNames` as a text column; #16 defines and tests the compact format.
- Alternative: add an encoder here.
- Reason: the format decides how two sets compare (order, duplicates, separators), so it is detection logic and belongs with the diff and its tests.

### M2-12: Settings and encrypted-key tables are left to #20 and #41
- Choice: no tables for them yet; each issue adds its own migration (confirms M2-5).
- Alternative: create them now, as the text of #14 lists them.
- Reason: their shape depends on designs those issues own; a guessed schema would need another migration.

## 2026-12-15, issue #13 (completion percentage rule)

### M2-13: A game without achievements has no percentage
- Choice: `CompletionRule.Percent(unlocked, total)` returns `null` when `total` is 0, and `IsCompleted` returns false for it. Callers must check for null before they show or sort a percentage.
- Alternative: return 0.0 for a game with no achievements.
- Reason: 0.0 would look like "0% done" in lists and sorting, which is a different state from "nothing to achieve" (SPEC D17 keeps these games in a separate list).

### M2-14: Impossible counts throw instead of being clamped
- Choice: a negative count, or `unlocked` greater than `total`, throws `ArgumentOutOfRangeException` from both functions.
- Alternative: clamp the values to the valid range.
- Reason: such counts mean the fetched data is wrong. Clamping would hide the bug and could show 100% for a game that is not complete. The fetch and detection code (#16 to #18) can catch the exception and treat the game as "unknown" (SPEC D6).

## 2026-12-15, issue #16 (snapshot comparison and diff)

### M2-15: The API-name set is stored as sorted names joined by a newline
- Choice: `ApiNameSet.Encode` writes the distinct names, sorted ordinally (case-sensitive), joined by `\n`; the empty set is the empty string. The form is canonical, so equal sets give equal text. `Decode` accepts any order and repeated names, and throws `FormatException` for an empty entry or a carriage return (corrupt data). A name that is empty, only white space, or contains a line break cannot be stored and is rejected.
- Alternative: a JSON array, or a delimiter-free length-prefixed format.
- Reason: Steam API names are identifiers without line breaks, so a newline is the most compact readable form; canonical text makes a stored value easy to check by eye. The existing smoke test already used this shape.

### M2-16: "Totals" in D7 means the total and the unlocked count
- Choice: a snapshot is written on the baseline, or when the total, the unlocked count or the API-name set differs from the last snapshot (`SnapshotDiff.SnapshotRequired`). An unlock alone therefore writes a snapshot; an unlock plus a relock that keep both counts does not. SPEC 5.5 now says this explicitly.
- Alternative: write only when the total or the name set changes (unlocks never write).
- Reason: "previously completed" comes from the snapshot history (SPEC 5.5). If finishing a game by unlocking did not write a snapshot, a game completed after its last snapshot and then given a new achievement would never show lost completion, which is the core feature. Unlocks are few per day, so D7's size goal holds.

### M2-17: Newly unlocked and newly locked names come from the stored achievements, not the snapshot
- Choice: `SnapshotComparer.Compare(lastSnapshot, storedAchievements, fetched)` takes added and removed names from the last snapshot's name set, and unlock changes from the game's current-state `GameAchievement` rows (which `IGameStore.FindAsync` already returns). Only names present in the snapshot, in the stored rows and in the fetch can be newly unlocked or locked; a name missing from the stored rows has an unknown previous state and is reported as neither. An added achievement that is already unlocked is reported as added only. On the baseline every list is empty, even if stored rows exist.
- Alternative: store the unlocked names in the snapshot too, or report every unlocked added name as newly unlocked.
- Reason: a snapshot records counts and names but not which names were unlocked, and adding that would change the SPEC 5.5 snapshot format; the current-state table already has the flags. Nothing is invented for unknown previous states.

### M2-18: Duplicate or unusable API names in a fetch throw `InvalidAchievementDataException`
- Choice: a fetched list with the same API name twice (ordinal), or a name that is empty, white space or has a line break, throws `InvalidAchievementDataException` (Core.Detection) with a fixed message that names no achievement. The caller treats the game as "unknown" for that refresh (D6). A corrupt stored name set in the last snapshot throws the same exception from `Compare` (wrapping the `FormatException` of `ApiNameSet.Decode`), so one bad row cannot end the whole refresh; such a game stays unknown on every refresh and should appear in the refresh's failed-games list (#25). Review follow-up on PR #93.
- Alternative: drop duplicates (keeping either unlock flag) and continue.
- Reason: duplicates mean the data is wrong, and picking one copy would guess the unlock state (same reasoning as M2-14). A dedicated exception type lets the refresh engine catch exactly this case without hiding programming errors.

### M2-19: An empty fetch is a normal comparison only when the last snapshot was empty too
- Choice: `Compare` accepts an empty list (a "no achievements" result). With no snapshot it is an empty baseline (total 0, empty set); after an empty snapshot it changes nothing and writes no snapshot; a later non-empty fetch reports every name as added. If the last snapshot had achievements and the fetch is empty, the diff is `IsUnknown`: no lists, no snapshot, and the counts, completed flag and names are those of the last snapshot, so the next fetch is still compared with the last non-empty set. Review follow-up on PR #93.
- Alternative: compare it like any other fetch (every name removed, a 0/0 snapshot), or never emit lost completion at total 0 and compare the next fetch with the last non-empty set.
- Reason: Steam can answer `success` with a missing or empty list, which the client maps to "no achievements", not `Failed`. Comparing it normally would give a false lost completion and removed event, then a flood of "new" achievements that hides the real new one (SPEC goal 1). Deciding it in the comparer means #17/#18 cannot get it wrong. Cost: a developer really removing every achievement of a game is never recorded; that is rare and safer than false events. Whether the refresh writes snapshots for no-achievement games is decided by #17/#18.

## 2026-12-16, issue #17 (event detection)

### M2-20: Lost completion and completion regained are gated by the lost-completion marker
- Choice: `EventDetector` reports `LostCompletion` when the fetch is below 100%, any stored snapshot was at 100% (`StoredGame.WasEverCompleted`) and `Game.LostCompletionSince` is not set; it reports `CompletionRegained` when the fetch is at 100% and the marker is set. The marker is the record that a loss was reported, so a later unchanged refresh reports nothing, a loss after an intermediate below-100% snapshot that was never marked is still reported (once), and a game that regains and then loses completion again reports both transitions again. Completing a game that never lost completion gives no event. A relocked achievement on a completed game also counts as lost completion (SPEC 5.5 defines the event by the counts only; R6). SPEC 5.5 now says this.
- Alternative: compare only the latest snapshot with the fetch (latest completed, now not).
- Reason: "previously completed" comes from the snapshot history (SPEC 5.5); latest-only would miss a loss whose first below-100% snapshot was not marked, while history-only without the marker would repeat the event on every refresh. #18 sets the marker on `LostCompletion` and clears it on `CompletionRegained`.

### M2-21: Unknown, failed, missing and baseline fetches give no events
- Choice: `EventDetector.Detect(appId, gameName, stored, fetched, globalPercents)` takes the fetch as an `AchievementsResult`, with null for a game missing from the fetch. Missing, `Failed`, `AuthorizationFailed`, invalid data (`InvalidAchievementDataException` from the comparer, caught here) and the emptied case of M2-19 return a `DetectionOutcome` with `IsUnknown`, no events and a fixed `UnknownReason` (no names, ids or keys). A game with no stored snapshot (not stored, or stored without a snapshot) is a baseline and gives no events, even when completed.
- Alternative: let the caller filter failed fetches and catch the exception itself.
- Reason: D6 is the most important safety rule; deciding it in one tested place means the refresh engine cannot get it wrong, and the reason text is ready for the refresh result (#25).

### M2-22: A no-achievement game gets an empty baseline snapshot; gaining reports one event only
- Choice: a "no achievements" result on the first fetch yields the empty baseline (total 0) and a snapshot is written, so "no achievements before" comes from the history (last snapshot total 0), not from `Game.HasAchievements`. When such a game gains achievements, only `NoAchievementGameGainedAchievements` is reported (listing every name), not also `NewAchievements`.
- Alternative: write no snapshot for no-achievement games and use `Game.HasAchievements`; or report both events.
- Reason: without an empty snapshot, the first non-empty fetch would be a baseline and the gain would never be reported. One event avoids two notifications for the same change; the gained message is the manual-acknowledge one (SPEC 5.6).

### M2-23: Event contents, order, and what #17 leaves to #18
- Choice: new and gained achievements take name and description from the fetch; removed achievements take them from the stored rows. The global % comes from the optional `globalPercents` lookup, else the stored row's cached value, else null. Events are ordered: lost or regained, then new or gained, then removed; their counts are those of the fetch. The detector returns the diff and the events only: building the new `Game` and `GameAchievement` state, the `GameDetectionResult`, the snapshot time and the marker time are #18's. `IGameStore` and the event types are unchanged.
- Alternative: have the detector build the whole `GameDetectionResult`.
- Reason: keeps this PR to detection; the current-state update and the marker belong to the persisting issue (#18), which can build the result from the outcome.
- Review follow-up on PR #95: #18 must set the marker on a `LostCompletion` event and clear it on `CompletionRegained`, whether or not a snapshot is written. An unmarked loss seen again unchanged gives `LostCompletion` with no snapshot; keying the marker on the snapshot would repeat the event on every refresh. Recorded in the `EventDetector` doc comment and on issue #18.

### M2-24: An empty game name never stops detection
- Choice: when `gameName` is empty or white space, `EventDetector` uses the stored game's name, else `App {appId}`. Review follow-up on PR #95.
- Alternative: throw `ArgumentException` (the first version).
- Reason: `SteamApiClient` maps a missing `GetOwnedGames` name to an empty string, so the input is possible; throwing would fail that game outside the "unknown" path and could hide a loss for as long as the name is missing. A display name is not detection data.

## 2026-12-16, issue #19 (notifications)

### M2-25: Messages are built by a pure factory, so #18 can save them with the game state
- Choice: `Core.Notifications.NotificationFactory` turns detection events into `Notification` entities (no store, no clock; the caller passes a UTC time and the profile is stamped by the data context). #18 adds them to the same context and transaction as the game state. `NotificationService.CreateAsync` is for other messages (for example refresh results) and deliberately has no "create from events" method.
- Alternative: a service that stores the messages for events itself.
- Reason: a separate save could leave a changed game without its message, or a message without the change.

### M2-26: Message text states only what the API shows
- Choice: fixed English titles and texts in invariant culture, one line per achievement ordered by API name: display name (else API name), description and global % when known. A rename appears as one message for a new and one for a removed achievement ("Steam no longer lists", "did not list before"), never as a rename (R4). Lost completion states only that the game was at 100% and is not now, because a relocked achievement also causes it (M2-20). All achievements are listed; a title over 256 characters is shortened.
- Alternative: guess renames by matching display names; name a cause; cap the list.
- Reason: SPEC R4 and R6; SPEC goal 1 asks to show exactly which achievements are new.

### M2-27: Acknowledge and read rules
- Choice: `MarkRead` does nothing on an unacknowledged manual-acknowledge message. `MarkUnread` works on every message and keeps `AcknowledgedAt`, so an acknowledged message marked unread can be read again by viewing. A second acknowledge keeps the first time. Acknowledge is accepted on any message. `AddAsync` refuses a lost-completion or gained message without `ManualAcknowledge`, and a manual message already read but not acknowledged. An unknown id, or an id of another profile, changes nothing and gives no error.
- Alternative: mark-unread clears the acknowledgement, so the button is needed again.
- Reason: SPEC 5.6 says such messages stay unread until the button is pressed; it was pressed. Keeping the time keeps the record.

## 2026-12-16, issue #18 (persist detection results)

### M2-28: The marker follows the events, set at save time
- Choice: `GameDetectionService.BuildResult` sets `Game.LostCompletionSince` to the save time on a `LostCompletion` event (an existing time is kept), clears it on `CompletionRegained`, and otherwise keeps it, whether or not a snapshot is written. SPEC 5.5 wording updated from "when a snapshot first shows the loss" to match.
- Alternative: key the marker on the new snapshot, as the old SPEC wording read.
- Reason: M2-23 review finding: an unmarked loss seen again unchanged has no snapshot and would repeat the event on every refresh.

### M2-29: One per-game apply service in Core; messages travel in the result
- Choice: `Core.Detection.GameDetectionService.ApplyAsync` does find, detect, build and save for one game; the refresh engine (M3) calls it per game. `GameDetectionResult` gains a `Notifications` list (built by `NotificationFactory.FromEvents` at the same time), and `GameStore.SaveAsync` saves state, snapshot and messages in one `SaveChanges` (one transaction). An unknown outcome (missing, failed, authorization failed, emptied or invalid data) returns before anything is saved.
- Alternative: let the store build the messages itself, or leave the find-detect-save glue to M3.
- Reason: the store stays persistence-only and needs no clock; the glue is small, testable now, and keeps M3 from re-deriving the marker rules.

### M2-30: Current state lists only what Steam lists now
- Choice: `GameAchievement` rows for API names the fetch no longer lists are deleted; the removal stays recorded in the snapshot and the "achievements removed" message. Cached display data (name, description, hidden, icons, global %) is kept when the fetch does not return it. Playtime and last played are kept from the stored game (they come from the owned-games list, M3). New rows are added through their `DbSet`, so the profile check applies to them.
- Alternative: keep removed rows in the current state with a flag.
- Reason: SPEC 5.5 calls `GameAchievement` current state and "never auto-deleted" covers history (snapshots, messages). Keeping stale rows would inflate counts in the UI; it would need a schema change the spec does not cover.

### M2-31: Applies for the same game are serialized in the service (review of PR #97)
- Choice: `GameDetectionService.ApplyAsync` takes a per-(profile, app) `SemaphoreSlim` around read-detect-save, so concurrent applies of the same game cannot duplicate a snapshot or a message. `GameStore.SaveAsync` no longer writes playtime or last played to an existing game (owned by the owned-games update, M3), and "latest snapshot" is the highest `Id`, not the latest `TakenAt`.
- Alternative: an optimistic check in `SaveAsync`, or leave the precondition to the refresh engine.
- Reason: small, testable now, and holds for any caller in this single-process app; SPEC 5.3 already forbids same-game overlap, this makes it safe by construction.

## 2026-12-16, issues #20 and #25 (settings store and refresh log)

### M3-11: Settings are stored as one row per value that differs from its default
- Choice: a non-profile key-value table `SettingOverrides` (migration `AddSettings`). `SaveAsync` keeps only the values that differ from the current defaults (the `Settings` section of `appsettings.json` over the built-in ones); reset deletes the rows. `LoadAsync` reads the database every time.
- Alternative: one row with a column per setting, or storing every value on save.
- Reason: a later change of a default still reaches settings the owner never changed, and a new setting needs no migration. Cost: a value saved equal to the default follows later default changes.

### M3-12: Names, units and limits of the settings
- Choice: `Concurrency` 1 to 16 (4), `BatchDelayMilliseconds` 0 to 10000 (250), `MaxAttempts` 1 to 10 (3, total attempts including the first), `BackoffBaseMilliseconds` 0 to 60000 (1000), `SanityThresholdPercent` 0 to 100 (50), rarity thresholds 0 to 100 and strictly ascending (1, 5, 20), `DailyEarliestTime` (00:00), `DailyRefreshEnabled` (true). Delay and backoff defaults equal those of the Steam client.
- Alternative: no upper limits, or "retry count" as retries after the first attempt.
- Reason: the spec gives defaults but no limits or units; the limits keep a typo from flooding Steam or stalling a refresh, and SPEC 5.4 counts attempts.

### M3-13: An unusable stored setting gives way to its default
- Choice: a stored value that does not parse, breaks a rule or names no setting is ignored with a warning that names only the setting (all three rarity thresholds together when their order is wrong). Invalid defaults in configuration, and invalid values on save, throw `SettingsValidationException`.
- Alternative: fail every load until the owner resets.
- Reason: one bad row must not stop every refresh; the owner's own configuration and input get a clear error.

### M3-14: A refresh is a running row that is finished once
- Choice: `IRefreshLogStore.StartAsync` adds a `Running` row and `FinishAsync` ends it; finishing a row that is not running (or of another profile) throws. "Last successful hard refresh" and "last full check" are the same query: newest by start time among succeeded hard rows. A row left running by a crash stays so and never counts.
- Alternative: write one row when the refresh ends.
- Reason: history shows a refresh that is running or never finished, and the daily job cannot mistake it for a success.

### M3-15: The failed-games list keeps app id and name, as JSON
- Choice: `FailedGameList` stores `[{AppId, Name}]` in `RefreshLog.FailedGames`, null when nothing failed; `GamesFailed` is the length of the list.
- Alternative: app ids only.
- Reason: a game that failed on its first fetch is not stored, so the history page could not name it later.

## 2026-12-16, issues #23 and #27 (refresh coordinator and progress)

### M3-21: A game is claimed per profile and app; the bulk refresh waits, a per-game request is refused
- Choice: `RefreshCoordinator` keys games by (profile, app id). `TryStartGame` is refused while anyone processes that game, including another per-game refresh. `EnterGameAsync` (bulk) waits for a per-game refresh of the same game to end, then processes it. "Unless it is for the same game" means the game being processed now, not any game in the bulk run's list.
- Alternative: the bulk refresh skips the busy game; or refuse per-game for every game still queued in the bulk run.
- Reason: waiting is short and leaves no game unchecked by a hard refresh; refusing the whole list would block per-game refresh for almost every game during a hard refresh. The claim covers fetch and apply, so an older fetch cannot be saved over a newer one.

### M3-22: Progress tracks bulk refreshes only
- Choice: `RefreshProgressService` follows hard and soft runs. A per-game refresh is not reported to it.
- Alternative: report per-game refreshes too.
- Reason: a per-game refresh may run beside a bulk one (SPEC 5.3) and would overwrite its counts; the game detail page can await its own single call.

## 2026-12-16, issue #21 (hard refresh)

### M3-31: A successful hard refresh creates one "refresh finished" message
- Choice: after all games, one `RefreshFinished` message with the checked, changed and failed counts. No "refresh failed" message is created here.
- Alternative: no summary message; or also create the failure message.
- Reason: SPEC 5.6 lists the type and the issue asks for notifications. The failure message and its "only once" rule belong to #24 and #26.

### M3-32: Games are fetched in parallel and saved one at a time as they arrive
- Choice: `Parallel.ForEachAsync` with the concurrency setting; each game is claimed (M3-21) around fetch and save; saves are serialized within the run. A cancelled or failed run keeps the games already saved.
- Alternative: fetch everything first and save at the end; or save in parallel.
- Reason: SQLite has one writer. Whether an abort must discard fetched games (staging or a transaction) is decided by #24.

### M3-33: A stored game missing from the owned list is left alone
- Choice: it is not fetched, not changed and not listed as failed.
- Alternative: list it as failed ("unknown") in every refresh.
- Reason: D6 forbids events either way, and a refunded or removed game would otherwise appear as failed for ever.

### M3-34: "Games changed" counts games past their first fetch that differ from the stored state
- Choice: total, unlocked count or name set differs, a name was unlocked or locked, or there was an event. Baselines and failed games do not count. "Games checked" includes failed games.
- Alternative: count every game that got a snapshot.
- Reason: the first run would otherwise report every game as changed.

### M3-35: Saved settings reach the Steam client through an options change token
- Choice: the engine loads the settings once per run and calls `ISteamRequestSettings.Apply`, which overrides `MaxConcurrency`, `RequestSpacing` (the batch delay, M1-13), `MaxAttempts` and `BaseDelay` and rebuilds the pipeline only when a value changed. The engine also fetches at most `Concurrency` games at once.
- Alternative: pass the settings with every client call.
- Reason: keeps `ISteamApiClient` unchanged and the limit in one place.

### M3-36: A stopped refresh returns a summary; per-game 401/403 is "unknown" for now
- Choice: a failed owned-games call or a storage error ends the run as `Failed` and returns a summary (Steam messages are shown, other errors get a fixed text). Cancellation logs `Aborted` and rethrows. A game answering `AuthorizationFailed` is counted as failed and the run goes on, so it can still end `Succeeded`.
- Alternative: throw on every failure; or abort on the first 401/403 already.
- Reason: the abort rules (SPEC 5.4) and the per-game 403 question are #24 and #85. No event can come of it (D6). #24 must change the last part.

### M3-37: Playtime and last played are written after all games are checked
- Choice: `IGameStore.UpdatePlayAsync` updates the stored games of the profile. When Steam gives no last played, the stored one is kept.
- Alternative: write them with each game; or clear the stored time.
- Reason: it also covers games whose achievements could not be fetched, and an aborted run writes nothing extra.

### M3-38: The engine does not create the profile
- Choice: `RunHardAsync` takes the profile id and requires it in the profile list; otherwise the run ends as `Failed`.
- Alternative: add a missing profile row on the fly.
- Reason: adding and choosing profiles is #43.

## 2026-12-16, issues #24 and #52 (refresh failure handling)

### M3-41: Fetch everything into memory, then save
- Choice: a hard refresh first fetches all games and holds the results. Saving starts only when no abort rule applies, one transaction per game as before. Replaces M3-32 and the last part of M3-36.
- Alternative: one database transaction around the whole run, or save as games arrive and undo on abort.
- Reason: SQLite has one writer, so a minutes-long transaction would block the rest of the app; undoing is error-prone. A full library is a few megabytes. Cost: a crash or shutdown during the fetch loses the fetched results, and a storage error during saving can still leave some games saved (each complete, with its messages).

### M3-42: A game refreshed on its own during the run is fetched again before saving
- Choice: the coordinator counts per-game refreshes; when the count of a game changed since its bulk fetch, the bulk run fetches it again under the claim. A 401/403 on that second fetch leaves only that game unknown.
- Alternative: skip the game, or hold every claim until saved.
- Reason: saving the older fetch over a newer per-game result would invent "achievements removed" or "completion regained"; holding the claims would block per-game refresh for the whole run (M3-21).

### M3-43: Only the fetch can be cancelled
- Choice: cancellation during the fetch ends the run as aborted with nothing saved and no "refresh failed" message. Once saving has started the token is ignored.
- Alternative: cancel between two saves.
- Reason: keeps "aborted means nothing was saved" true, and no half-applied refresh. Saving is local and short.

### M3-44: Outcomes and messages of a refresh that did not succeed
- Choice: a refusal (401, 403, missing key, private profile) and the sanity check end as `Aborted`; other errors and "no game could be checked" end as `Failed`. Every one of them creates one "refresh failed" message, with the same text as the summary. A per-game refusal names the game and links it, and cancels the other fetches.
- Alternative: `Failed` for all; or a message only for the abort rules.
- Reason: the history shows whether a rule or an error stopped the run, and SPEC 5.4 and #52 ask for a plain explanation. Suppressing repeats between retries of the daily job is #26.

### M3-45: "Previously known games" are the stored games that are in the new list
- Choice: the sanity check counts stored games of the profile that appear in the list, against all stored games; exactly the share passes. It runs before any fetch.
- Alternative: compare the size of the list with the number of stored games.
- Reason: a list full of other games is as suspect as a short one. Games gone from the account stay stored (M3-33), so after very many removals the owner may have to lower the threshold.

### M3-46: A run where no game could be checked is a failed refresh (review nit on PR #107)
- Choice: when every listed game is unknown the run ends `Failed`, writes nothing (not playtime either) and is not the "last full check". One checked game is enough to succeed. SPEC 5.4 says so now.
- Alternative: succeed as before, or a failure share (for example more than half).
- Reason: an all-failed run checked nothing and must not stop the daily job from retrying; the spec gives no share to use. A run where most but not all games fail still succeeds. If saving threw for any game, the message says that saving failed instead of blaming Steam or the network (review of PR #108, S1).

### M3-47: An unexpected error for one game makes only that game unknown (review nit on PR #107)
- Choice: an exception from one game's fetch or save is logged and the game is listed as failed; the run goes on.
- Alternative: fail the whole run, as before.
- Reason: D6. One game with bad data would otherwise stop every hard refresh. A fault that hits every game is caught by M3-46.

### M3-48: #52 is closed by the same PR
- Choice: `Closes #24` and `Closes #52`.
- Alternative: a separate PR for #52.
- Reason: its acceptance is the tests and the plain-words message of #24.

### M3-49: The owned-games call reports a pipeline timeout as a timeout
- Choice: `GetOwnedGamesAsync` catches `TimeoutRejectedException` like the other calls (nit 1 of the PR #107 review).
- Alternative: leave it as a new issue.
- Reason: without it the failure message would say "unexpected error" for the most likely failure, against #52's plain explanation.

## 2026-12-16, issue #85 (a refusal for one game)

### M3-51: A refusal for one game is checked against the owned list
- Choice: on a 401/403 for a game the bulk refresh calls `GetOwnedGames` again. Refused or private aborts as before; success leaves only that game unknown. Replaces the per-game abort of M3-44 (the message is then the general one, without a game link).
- Alternative: treat only 401 as a bad key and 403 as per game; read the "Profile is not public" text; trust the call at the start of the run; or probe with `GetPlayerSummaries`.
- Reason: Steam uses 403 both for a bad key and for this case. Only a call made after the refusal shows that a key was not revoked or the profile made private since, and `GetOwnedGames` is the call that depends on both.

### M3-52: The check runs after the 1st, 2nd, 4th, 8th... refusal and once before saving
- Choice: as in the title; the last one only if a game was refused since the previous check.
- Alternative: check after every refusal, or once after all fetches.
- Reason: every refusal could mean one extra large call per refused game. Checking once at the end would send every remaining request with a revoked key, against "abort immediately" (SPEC 5.4).

### M3-53: Refusals with no readable achievements at all abort the run
- Choice: if any game was refused and no game returned achievements, abort, naming and linking the first refused game.
- Alternative: trust the owned list alone, or abort when more than a share of the games is refused.
- Reason: the owner's key might still list the games of a profile that is private while every achievements call is refused (not verified). The run would otherwise count as a full check. A share would need a number the spec does not give. Limit: if the profile turns private in the middle of such a run and the list still works, the run succeeds with the later games unknown; the next run aborts. No event can come of it (D6). A library whose only games with achievements are all refused would abort every time.

### M3-54: A check that fails for another reason fails the run
- Choice: a timeout, 5xx or unreadable answer to the second `GetOwnedGames` ends the run as `Failed` with nothing saved.
- Alternative: carry on and treat the game as unknown.
- Reason: a revoked key or private profile cannot be ruled out. The call is already retried by the pipeline and the daily job tries again.

## 2026-12-16, issue #22 (soft and per-game refresh)

### M3-61: A soft refresh is the hard refresh over fewer games
- Choice: it reads the owned list first, then runs the same two phases, abort, failure and sanity rules over the stored incomplete games that are still listed. A stored incomplete game missing from the list is left alone (M3-33).
- Alternative: fetch straight from the stored games without the owned list; or apply the sanity check to hard refreshes only, as SPEC 5.4 words it.
- Reason: the list is needed for the refusal rules anyway and catches a private profile before any fetch. A list that looks wrong should not decide which games are fetched.

### M3-62: A soft refresh writes playtime only for the games it fetches
- Choice: completed and no-achievement games are not written at all.
- Alternative: update playtime and last played of every stored game from the list.
- Reason: the issue says a soft refresh never touches those games. The next hard refresh updates them.

### M3-63: A soft refresh creates a "refresh finished" message, a successful per-game refresh does not
- Choice: as in the title.
- Alternative: a message for both, or for neither.
- Reason: a bulk run takes minutes and may be left unattended; a per-game result is shown on the page that asked for it.

### M3-64: A per-game refresh works on a saved game and does not read the owned list first
- Choice: the name comes from the stored game, and playtime and last played stay as they are. A game not saved for the profile is refused (`Started` false), with no log row. The owned list is read only after a refusal. Replaced in the last sentence by M3-77.
- Alternative: read the owned list on every per-game refresh, which would also allow a game never saved.
- Reason: the game detail page only shows saved games, and the list is the largest call of the API.

### M3-65: A per-game refusal with a working owned list is a failed refresh, not an aborted one
- Choice: `Failed`, saying that the key and the owned list still work.
- Alternative: apply M3-53 literally (no achievements could be read, so `Aborted` with the key message).
- Reason: with one game that rule is always true, and it would blame the key for what SPEC 5.4 calls a per-game case.

### M3-66: Every per-game refresh that does not succeed creates a "refresh failed" message
- Choice: one message, linked to the game. Cancellation creates none (M3-43).
- Alternative: only for aborts, leaving a failed fetch to the summary and the log.
- Reason: the same rule as M3-44.

### M3-67: M3-53 also applies to a soft refresh
- Choice: if a game is refused and none of the soft refresh's games could be read, it aborts.
- Alternative: let a soft refresh succeed with those games unknown.
- Reason: the same abort rules for both. Limit: if the only incomplete games are ones Steam always refuses, every soft refresh aborts.

## 2026-12-16, issue #26 (daily refresh)

### M3-71: The daily job refreshes the selected profile, else the configured SteamID
- Choice: the profile selected in the UI; while none is selected, the SteamID64 that the credential resolver gives. Without that profile in the profile list, or without an API key, the job does nothing and writes nothing; it looks again at the next check. A key that is set but malformed still runs, so the refresh reports it.
- Alternative: only the selected profile; or add the missing profile row.
- Reason: nothing selects or adds a profile yet (#43, #106), so the selected profile alone would never run. Adding rows is #106.

### M3-72: One "refresh failed" message per streak of failures
- Choice: after a failed or aborted hard refresh (manual ones too), the job's retries create no message until a hard refresh succeeds, also on later days. The daily job passes this to the engine (`RunDailyAsync`); manual refreshes always report. The log row is written for every retry.
- Alternative: one message per local day, or one per distinct cause.
- Reason: SPEC 5.3 asks for one message, not one per retry. "Last full check" and the refresh history still show that it keeps failing. A cause that changes during a streak gets no new message.

### M3-73: Cool-down and streak come from the refresh log
- Choice: the latest finished hard row (`FindLastFinishedHardAsync`) decides, so a restart keeps both. A failure that left no log row is remembered in memory until the app stops.
- Alternative: memory only, or a new table.
- Reason: a restart must not retry at once or repeat the message, and no schema change is needed. After fixing the cause the owner may wait up to an hour, or start a manual refresh (M4).

### M3-74: A cancelled refresh gets its own outcome, `Cancelled`
- Choice: replaces "ends the run as aborted" of M3-43 for the log row and summary (all three modes). Stored by name, so no migration.
- Alternative: keep `Aborted` for both.
- Reason: closing the app during a fetch would otherwise count as a failure: an hour's cool-down, and the next real failure would get no message.

### M3-75: "Today" goes by when a refresh started; timing of the checks
- Choice: a successful hard refresh counts for the local day on which it started. First check 30 seconds after startup, then every 5 minutes. A failure time in the future (clock set back) does not block.
- Alternative: go by the finish time.
- Reason: a run started before midnight checked most games on the old day; it is also the time "last full check" sorts by.

### M3-76: The one-hour cool-down is the same for every cause
- Choice: no longer wait for a private profile, although with the M3-53 case each retry requests every game (about 2,100 refused requests an hour, about half of Steam's documented 100,000 a day if the app runs all day).
- Alternative: back off further after repeated aborts.
- Reason: SPEC 5.3 says one hour. Worth revisiting if the case shows up in practice.

## 2026-12-16, issue #114 (per-game refresh of a game no longer listed)

### M3-77: A per-game refresh reads the owned list before the fetch
- Choice: every per-game refresh reads the owned list first. A game not in it is not fetched and nothing is saved: `Failed`, counted as one checked and failed game, with a "refresh failed" message that says it is not in the list. A list that cannot be read saves nothing either. The list is not read a second time after a refused fetch. Replaces the last sentence of M3-64.
- Alternative: trust the refusal (403) Steam gave for the one sampled app outside the library; or read the list only when the fetch would mark a lost completion.
- Reason: how Steam answers for a removed game is not verified, and a false lost completion stays until 100% is regained (D6). One check for every result is simpler than one for some events. Cost: one large call per per-game refresh. Limit: a bulk refresh that read the list before the game was removed can still save its own later fetch of it, as it can for any game in its list.

### M3-78: An unlisted game is a failed refresh, not a quiet success
- Choice: the same outcome as any other game that could not be checked (M3-66). The stored game stays as it is (M3-33).
- Alternative: `Succeeded` with a note; or no "refresh failed" message.
- Reason: nothing was checked, and the owner pressed the button for that game.

## 2026-12-16, issues #28 and #29 (app shell and reusable components)

### M4-1: "Local time" is the server machine's time zone, no browser script
- Choice: `LocalTime.Show` converts the stored UTC instant with `TimeZoneInfo.Local` on the server, format `yyyy-MM-dd HH:mm`.
- Alternative: read the browser's time zone through JavaScript interop, per user.
- Reason: the app runs on the owner's machine (SPEC D11), so the server's zone is the owner's zone. It avoids hand-written JavaScript (SPEC D8). Revisit only if the app is ever hosted elsewhere.

### M4-2: The navigation bar is always expanded
- Choice: Bootstrap `navbar-expand` with no collapse toggle, so no JavaScript is needed. The layout targets desktop widths (SPEC 3).
- Alternative: `navbar-expand-lg` with a toggler, which needs `bootstrap.bundle.js` (not loaded).
- Reason: SPEC 3 says no mobile design. The toggler would otherwise be dead on narrow screens.

### M4-3: Page URLs
- Choice: `/` Home, `/games`, `/rarity`, `/next-to-get`, `/notifications`, `/refresh-history`, `/settings`. The game detail route `/games/{appId}` is left to #32. `/configure` is unchanged.
- Alternative: `/next` or `/nextToGet`.
- Reason: the spec names the pages but not the URLs; lower-case hyphenated paths are the usual form. Pages are stubs until their issues land.

### M4-4: The profile switcher is a disabled placeholder
- Choice: a disabled "Profile" button in the navigation bar, with a tooltip that points to #43.
- Alternative: a working dropdown listing profiles.
- Reason: the profile list and switching are #43 and the settings work. Showing the SteamID here would also put it in the page for no benefit.

### M4-5: The unread badge counts the active profile only and caps at "99+"
- Choice: `NavBadgeViewModel` (scoped per circuit) asks `INotificationStore.CountUnreadAsync` for `IActiveProfile.ProfileId`. With no profile it returns 0 and queries nothing. The text is the count up to 99, then "99+". It refreshes when `LoadAsync` runs, that is on each new page load of the layout. Live updates come with #33.
- Alternative: a live push from the refresh engine now.
- Reason: SPEC 5.6 asks for the count; a push channel belongs to the notifications work.

### M4-6: Hidden achievements show "Hidden" while locked
- Choice: `AchievementText` returns "Hidden achievement" as the title and "Hidden until unlocked" as the text when the achievement is hidden and locked. Unlocked hidden achievements show the name and any text the API sent. No text means "No description".
- Alternative: show the API text even while locked.
- Reason: SPEC D15 and R1 (the API sends no hidden text, and the locked state is kept private).

### M4-7: Progress bar uses the native `<progress>` element
- Choice: `ProgressBar` renders `<progress value max=100>`, styled in `app.css`. The percentage comes from `CompletionRule` (Core), so the bar and the text agree with the rest of the app.
- Alternative: a Bootstrap `.progress` bar, whose width needs an inline `style`.
- Reason: SPEC 5.8 forbids inline styles. The native element needs none.

### M4-8: Game header images come from Steam's CDN by URL
- Choice: `GameImage.HeaderUrl(appId)` returns `https://cdn.akamai.steamstatic.com/steam/apps/{appId}/header.jpg`. Only the app id is in the URL.
- Alternative: take the URL from the API response (not stored today).
- Reason: SPEC 3 says icons load from Steam's CDN by URL. The URL has not been checked live in this PR (no network calls in tests, SPEC 6); if it is wrong, only `GameImage` changes.

### M4-9: Component tests: none with bUnit
- Choice: no bUnit tests, because bUnit is not an approved package (issue #29). The logic lives in `Presentation` helpers and the view-model, all tested without the UI.
- Alternative: request approval for bUnit.
- Reason: the issue allows "no tests" when components hold no logic. Adding a package needs approval (CLAUDE.md hard stop).

### M4-10: The lost-completion marker is defined once
- Choice: `LostCompletionMarker.razor` with the class `.lost-completion-marker`. `GameCard` uses it, and later pages must too.
- Alternative: inline markup on each page.
- Reason: SPEC acceptance for #29 asks for one visual definition.

### M4-11: Notification and card links are passed in, not guessed
- Choice: `GameCard.DetailUrl` and `NotificationItem.GameUrl` are optional parameters set by the caller. Components build no game route themselves.
- Alternative: components build `/games/{appId}`.
- Reason: that route does not exist until #32. Callers decide what links where.

### M4-12: CSS variables and styling
- Choice: `wwwroot/css/variables.css` holds the theme (colours, rarity colours, spacing, a dark-mode override). `wwwroot/css/app.css` reads them. Both are linked from `App.razor` after Bootstrap.
- Alternative: vendor Bootstrap or use LibMan.
- Reason: M1-3 decided Bootstrap comes from the CDN with SRI.

### M4-13: Known gap seen during the local check (not fixed here)
- Observation: when run with `dotnet run`, `/_framework/blazor.web.js` returned HTTP 500 (`FileNotFoundException` for `wwwroot/_framework/blazor.web.js`). Pages still render on the server, and the navigation links work as plain links. The same script link exists on `main`. Not investigated further in this PR; it affects Blazor interactivity and should get its own issue if it persists in CI or on the owner's machine.

## 2026-12-16, issues #117, #30 and #34 (Home page and refresh buttons)

### M4-14: blazor.web.js is fixed with `UseStaticWebAssets`, not a launch profile
- Choice: `builder.WebHost.UseStaticWebAssets()` in `Program.cs`, so build output serves the framework script in any environment. Published output is unchanged.
- Alternative: add `launchSettings.json` that sets the Development environment.
- Reason: Development also turns on User Secrets, which would change where the key and SteamID come from. The README's `dotnet user-secrets` steps therefore still do not apply to a plain `dotnet run` (issue #119).

### M4-15: The Home page shows only the profile selected in the UI
- Choice: `HomeViewModel` and `RefreshViewModel` use `IActiveProfile`. With none selected the page shows an empty state and the buttons are disabled.
- Alternative: fall back to the configured SteamID, as the daily job does.
- Reason: how a profile gets chosen belongs to #106.

### M4-16: Overall completion is unlocked over total across all games
- Choice: all unlocked achievements divided by all achievements, rounded down to one decimal. The "Achievements" figure is the total, and the game count includes games without achievements.
- Alternative: the average of the per-game percentages, as Steam's profile does.
- Reason: SPEC 5.7 defines completion as unlocked divided by total.

### M4-17: Buttons are disabled while a bulk refresh runs
- Choice: both buttons are disabled while progress is running; a refusal that still arrives is shown as a message. A refresh runs on the thread pool and is not cancelled when the page is left.
- Alternative: keep the buttons enabled so that every extra click shows the refusal.
- Reason: a disabled button says the same thing without an error.

### M4-18: The result summary shows checked and failed games
- Choice: the summary is built from the app-wide progress result (mode, outcome, games checked and failed, reason), so a daily refresh shows too. Changed games and events are on the Refresh history page. Five recent notifications are shown.
- Alternative: keep the full `RefreshSummary` of clicks made on this page.
- Reason: it gives one behaviour for every way a refresh starts.

## 2026-12-16, issue #106 (the configured profile)

### M4-19: The configured profile is added and selected at startup
- Choice: after the migrations and before the app listens, `ConfiguredProfileSetup` adds the configured SteamID64 to the profile list (if missing) and selects it if no profile is selected. A change of the SteamID takes effect at the next start. A SteamID set without a key is added too. An invalid value adds nothing and logs a warning without the value.
- Alternative: add it lazily on the first refresh or page load; or move the profile switcher (#43) earlier.
- Reason: one defined point that the pages, the buttons and the daily job all come after. A selection made another way (for example one #43 persists) must be restored before this step, and then wins.

### M4-20: Name and avatar are fetched at startup, with a ten-second limit
- Choice: `GetPlayerSummaries` is called while the profile has no name and a key is set. The start waits at most 10 seconds; any failure leaves the profile without name and avatar until a later start. A stored name is not refreshed.
- Alternative: add the profile without them until #43; or fetch in a background service.
- Reason: SPEC 5.1 says adding a SteamID fetches both, and the Home page shows them. A background fetch would need the pages to reload for a one-time call.

### M4-21: The other profiles in the list are left as they are
- Choice: if the configured SteamID changes, the new one is added and selected; earlier profiles and their data stay.
- Alternative: select the only listed profile when none is configured.
- Reason: switching never deletes data (SPEC 5.5). With no SteamID configured nothing is selected; choosing in the UI is #43.

## 2026-12-16, issues #31, #32 and #118 (Games, Game detail, dark mode)

### M4-22: The Games list is paged, 60 games at a time
- Choice: `GamesViewModel` shows one page of 60 cards; a change of tab, sort, filter or search goes back to page one.
- Alternative: Blazor's `Virtualize`.
- Reason: paging suits a card grid without fixed row sizes, and is unit-tested in the view-model.

### M4-23: Each sort has one direction
- Choice: name A to Z (the default), completion highest first (by the exact share, not the rounded percentage), achievements left fewest first, last played latest first with never played last. Completion ties go by fewer left, then last played, then name.
- Alternative: a reverse-order toggle.
- Reason: the spec and the issue name the sort keys only. The completion ties match "Next to get" (SPEC 5.7).

### M4-24: The filters do not apply to the no-achievement tab
- Choice: that tab is sorted by name and follows the search only.
- Alternative: show the sort and filter controls there too.
- Reason: completion, achievements left and lost completion mean nothing without achievements.

### M4-25: "New since the loss" is compared with the last snapshot at 100%
- Choice: while a game is marked lost, the achievements whose API names are not in its newest completed snapshot are marked "New". Without a readable completed snapshot nothing is marked. Detection is unchanged.
- Alternative: compare with the snapshot just before the marker was set.
- Reason: the last complete set is what the owner had finished, also when more achievements arrive after the loss.

### M4-26: Achievement order on the detail page
- Choice: new since the loss first, then unlocked (latest first), then locked (highest global percentage first, else by the shown name).
- Alternative: Steam's own order, which is not stored.
- Reason: what needs attention comes first, then what is easiest to get.

### M4-27: Hidden achievements stay hidden while locked, and icons and percentages wait for #35 and #36
- Choice: M4-6 is kept, and the view-model removes the name and description of a locked hidden achievement. Icons, the hidden flag and global percentages are shown when stored; nothing stores them yet, so a row has an empty icon box until the schema and percentage caches exist.
- Alternative: fetch the schema and percentages from the detail page now.
- Reason: that lazy loading is its own work (#35, #36, Milestone 5).

### M4-28: Home links its games and notifications to the detail page
- Choice: the lost-completion cards and recent notifications on Home now link to `/games/{appId}`.
- Alternative: leave them unlinked until #33.
- Reason: M4-11 left the links to the caller, and the route now exists.

### M4-29: Dark mode redirects Bootstrap's variables in CSS
- Choice: `variables.css` sets Bootstrap's `--bs-*` colours inside the dark media query, and lightens the accent colour.
- Alternative: set `data-bs-theme="dark"` from a script.
- Reason: no hand-written JavaScript (SPEC D8), and the theme still follows the system.

### M4-30: User Secrets are read because `dotnet run` uses a Development launch profile
- Choice: `src/ReAchieve.Web/Properties/launchSettings.json` sets `ASPNETCORE_ENVIRONMENT=Development` (no URL; the listen address stays `Web:ListenUrl`). `dotnet run` and Visual Studio then read User Secrets, with environment variables winning. `UseStaticWebAssets` (M4-14) stays for the built program started directly.
- Alternative: add User Secrets in `Program.cs` in every environment.
- Reason: SPEC 5.1 says User Secrets are for development, and this is the standard .NET way, with no change to how configuration is layered. Development also brings the developer exception page (exception text and request details in the browser, on this loopback-only app; Steam client exceptions never carry the key) and dependency injection scope validation. The built program or a published copy still reads only environment variables.

## 2026-12-16, issue #33 (Notifications page and unread badge)

### M4-31: Interacting marks only the message that was used
- Choice: a click on a message, its game link or its "Mark as read" button marks that one message read. Leaving the page marks the other normal messages shown.
- Alternative: any interaction marks every normal message read.
- Reason: the others stay highlighted while the user is still reading.

### M4-32: A message marked unread stays unread when that visit ends
- Choice: leaving the page skips messages marked unread during the visit, unless they are used again. The next visit treats them as any unread message.
- Alternative: leaving marks them read like the rest.
- Reason: otherwise "Mark as unread" would be undone by the next navigation.

### M4-33: A manual-acknowledge message marked unread needs Acknowledge again
- Choice: the page never marks such a message read; only the Acknowledge button does. The first acknowledge time is kept.
- Alternative: treat an already acknowledged message as a normal one.
- Reason: SPEC 5.6 ties these messages to the button, whatever was done before.

### M4-34: Only what a visible page showed is marked, before the next page reads
- Choice: a prerendered page marks nothing. A navigation inside the app marks the messages read before it happens; reloading or closing the tab does so when the component is disposed. Messages that arrive after the list was read stay unread.
- Alternative: mark only on disposal.
- Reason: the next page is initialized before the old one is disposed, so Home still showed the messages as new.

### M4-35: When the badge and the list are read again
- Choice: the badge is read again after actions on the Notifications page, when a bulk refresh ends (also the daily one) and after a per-game refresh. The open list does not reload by itself, other browser tabs are not synchronized, and all messages are listed without paging. Messages on Home are not marked by clicking them there.
- Alternative: a change signal from the stores, live list updates and paging.
- Reason: one local user; this covers every write the app makes today.

### 2026-12-16: faster process (owner request)
- Choice: one orchestrator for M5 to M7 with automatic resume after the 5-hour limit, groups of up to five issues, one review round, usage logged per milestone.
- Alternative: one orchestrator per milestone and per-PR usage rows.
- Reason: most elapsed time was idle waiting. The per-label usage table is dropped from now on.

### 2026-12-16: CI no longer blocks PRs (owner approved)
- Choice: agents verify locally and merge at once; CI runs on main after each merge; the required status check is removed.
- Alternative: keep the required check on every PR.
- Reason: 2-3 minutes per PR for results that mostly repeat local tests. A broken main is possible for a few minutes.
