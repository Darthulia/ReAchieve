# ReAchieve

A personal, local Steam achievements dashboard (Blazor Server, .NET 10, EF Core, SQLite). Its core feature is detecting games that lost 100% completion because new achievements were added.

`SPEC.md` is the authority. Read it before any work. The owner does not write the code; agents implement the spec.

## Orientation

1. Read `SPEC.md` first. If reality disagrees with it, update it in a PR and say so in the PR description. Never drift silently.
2. Answer in English, concisely, with no emojis. Ask when something is unclear (but see "Ambiguity" below for when to decide instead).
3. The owner does not write the code. Explain decisions briefly in PR descriptions, not by lecturing.

## One fresh agent per PR (important)

- Every PR is handled by one fresh agent, start to finish: read the issue, branch, implement, open the PR, verify locally, merge, delete the branch, report. Then that agent ends. It does not continue with a second PR.
- Group issues: one agent and one PR may take up to five related `model:light` or `model:standard` issues (for example parts of the same page or feature), closing each with its own `Closes #n`. The agent runs on the highest tier among them. Two `model:strong` issues may share a PR only when they are parts of one feature; otherwise a strong issue is alone. Prefer fewer, larger PRs. If one issue in a group blocks, move it out of the PR and finish the others.
- This prevents context rot. State lives in GitHub (issues, PR descriptions, `SPEC.md`) and in the code, never in an agent's memory. A fresh agent must be able to work from those alone.
- Write issues and PR descriptions so a fresh agent can pick up without further questions. If you stop blocked, leave the issue with a clear comment saying what was done, what is left and what blocks.
- The coordinating session picks the next issue and starts a new agent for it. A working agent never carries over into the next PR.

## Orchestrator

- The orchestrator is thin and stateless. Its state is the GitHub issue board, so it can be restarted at any point and pick up from the board. It must not accumulate long context across many issues.
- Its job: pick the next open issue (or group of small issues) in milestone order, start one fresh agent for it, read that agent's report, verify the result itself, and relay anything that needs the owner's decision. It does not implement issues.
- A report is a claim, not proof. Before treating an issue as done, check on GitHub that the PR is merged, the diff matches the issue and CI on `main` is not red.
- Model tiers are set per issue by a label: `model:strong` for hard or risky issues (snapshot diff and event logic, the refresh engine, profile isolation, secrets and key redaction), `model:standard` for the rest, `model:light` for routine work (scaffolding, README, CI, simple pages). An issue without a label is `model:standard`.
- No reviewer agents. The implementing agent verifies and merges.
- Run independent work in parallel: up to three agents at once when none needs another's result and their file areas don't overlap, each in its own branch and worktree. Do the usage check before each start; parallel work reaches the 5-hour limit sooner.
- Usage check before every agent start: call the usage tool (`get_usage`) first. Do not start a new agent if the 5-hour limit is at 85% or more. Never start an agent on `model:strong` when it is at 70% or more; run lighter issues meanwhile. When the 5-hour limit blocks all remaining work, set one timer for just after the reset (a scheduled wakeup or a one-time scheduled task, not a polling loop), tell the owner the time, and resume by yourself. If no timer tool works, say so and give the reset time. If the weekly limit is at 90% or more, stop and tell the owner. These thresholds are the owner's to change.
- Usage log: no rows per PR and no usage PRs between milestones. Note the 5-hour and weekly percentages at the start and end of each milestone in your reports.
- The orchestrator follows every hard stop and secret rule in this file.

## Continuing across milestones

- One orchestrator runs all remaining milestones up to M7, in order. It does not stop, hand off or wait for the owner between milestones. It stays thin: state is on the board, so it can be restarted at any time.
- A milestone is finished when every issue in it is closed through a merged PR, verified on GitHub, and CI on `main` is green. Then start the next one right away.
- An issue that needs the owner does not stop the run: ask, carry on with everything that does not depend on it, and report it again at the end. Hard stops still halt the affected work.
- After M7, stop, summarise the project and ask the owner what comes next. "Later" work is never started automatically.

## Good enough

- The goal now is a working program. Build what `SPEC.md` specifies, simply, and stop there.
- No early optimization, no extra features, no hardening, refactoring or polish beyond the spec, even if it seems sensible.
- Do not nitpick. Fix only what stops the issue's acceptance criteria from working. Imperfections can wait until there is a working program.
- Keep PR descriptions and reports short. Test what matters for the acceptance criteria; do not chase edge cases.

## Ambiguity

- If something can be read two different ways, make a decision and keep working. Do not stall.
- Tell the owner what you chose, where and why, but only for choices they would notice or might want different (behaviour, data, UI). Put them in one or two lines each under "Decisions made" in the PR description and in the final report. Obvious or inconsequential choices are not recorded. There is no decision log file; do not add to `docs/DECISIONS.md`.
- A choice that breaks a decision in `SPEC.md` is not a free choice: stop and ask (see hard stops).

## Secrets (never negotiable)

- Never hardcode, print, echo, log or commit the Steam API key or the SteamID. Use User Secrets or environment variables. Never read `secrets.json` or the Data Protection key ring.
- Stop and ask if a diff contains anything that looks like a secret (a 32-character hex string, a 17-digit number starting with 7656119). Never put real data in tests or fixtures.

## Workflow

- Never commit to `main`. Work on `feature/<name>`, `fix/<name>` or `chore/<name>` branches, with conventional commits (`feat:`, `fix:`, `test:`, `chore:`).
- Work from GitHub Issues, one issue per PR (or a related group, see "One fresh agent per PR"), with `Closes #n` for each. If an issue is missing, create it first.
- Pre-authorized, no need to ask: pushing branches, opening PRs, squash-merging your own PR once local verification passes, deleting merged branches, and creating issues and labels.
- Local verification, required before every merge (CI does not block PRs): merge `origin/main` into the branch, then run `dotnet build -c Release`, `dotnet test -c Release`, `dotnet list package --vulnerable --include-transitive` and `dotnet list package --deprecated`. All must be clean. State the result in the PR description.
- CI runs on `main` after each merge. The orchestrator checks it before starting an agent (do not wait for a run in progress). If it is red, fixing it comes before any other work.
- Never authorized: force-push, rewriting history, deleting the repo or issues, changing the repo visibility, disabling branch protection or CI, and merging with a failing local build, test or package check.
- Hard stops, where you halt and ask the owner:
  - Local verification still fails, or CI on `main` is still red, after 3 fix attempts.
  - A change breaks a decision in `SPEC.md`, or needs a new package or design change the spec doesn't cover.
  - A diff contains something that looks like a secret.

## Design tweaks: the owner accepts before anything is committed

- This applies only when the owner asks for a design tweak: a change to how something looks or is laid out, such as spacing, width, colours or the arrangement of a page. It does not apply to new pages, features, bug fixes, or states and wording that follow the spec, even when they touch the UI. Those follow the normal workflow.
- For a bigger layout change, the orchestrator first shows a mock image and waits for a yes before starting an agent.
- The agent leaves the work uncommitted in its worktree and runs it with `dotnet watch`: the `dashboard` entry in `.claude/launch.json` (temporary data root, no real secrets, `http://localhost:5081`), so edits show without a restart. The agent ends with a short report: the address, what changed, and any decisions. To see it with their own data, the owner closes the running app (only one instance can run) and runs `dotnet watch --project src/ReAchieve.Web` in that worktree.
- After the owner replies, the same agent applies any tweaks and shows them in the same preview, or, once the owner accepts, commits, opens the PR, verifies and merges. This is the one exception to "ends after the report" in "One fresh agent per PR".

## Code and tests

- Test-first (red, green, refactor) for the Core logic. Tests use fake HTTP only and never touch the real Steam API.
- Strict layers: Core depends on nothing, Infrastructure on Core, Web on both. No business logic in Blazor components.
- Before adding or choosing a package, check its current version and support status. Don't rely on memory, and don't use deprecated packages (for example use `xunit.v3`).
- Keep nullable reference types and warnings-as-errors green. Don't suppress warnings to pass the build.

## Parallel work

- Only one agent edits a given file area at a time. Parallel agents use separate branches and worktrees.
- Don't rename, move or delete files outside the task's scope. Folders outside this project are off limits.

## Scope

- Do only what the issue or issues in the PR ask. Do not fix unrelated things. Open a new issue only for a real bug that breaks a specified feature; mention anything else in one line of the report or not at all.
