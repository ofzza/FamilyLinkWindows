# AGENTS.md

Guidance for AI coding agents when working in this repository.

## Keeping documentation and tests current

[WORKFLOW.md](./WORKFLOW.md) › "Documentation and tests" says when these are updated. In this project:

- **`README.md`** is the user-facing documentation: what the project is, how to get it, how to use it (`# Usage`), and how to develop it (`# Development`).
- **A project's own `README.md`** (`src/<Project>/README.md`, `tests/<Project>/README.md`, ...) holds the detailed documentation of that project: its file-level layout, public surface and design.
- **`CONTRIBUTE.md`** is the contributor-facing documentation: reporting issues, the contribution workflow and branching, and the architecture and glossary.
- **`AGENTS.md`** (this file, included by `CLAUDE.md`) is the agent-facing documentation: layout, commands, testing, conventions and gotchas. It summarises the rules and points at the READMEs. Do not copy README content in here, because copies drift. When a fact belongs in a README, put it there and link to it.

New or changed behaviour gets tests in the matching test project under `tests/`.

Concrete triggers:

| A change that ...                                                    | ... requires updating                                                                                                         |
| -------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------- |
| changes behaviour or code                                            | the tests covering it                                                                                                         |
| adds, removes or changes public API                                  | that project's README, and any example that demonstrates it                                                                   |
| adds, removes or renames a file, directory or project                | that project's README layout, [Layout](#layout) below, the `README.md` path table, and `FamilyLinkWindows.slnx` for a project |
| changes a build or test command, the CI workflow, the TFM or the SDK | [Commands](#commands) / [Continuous integration](#continuous-integration) below, and `# Development` in `README.md`           |
| introduces, renames or retires a concept or term                     | the glossary in `CONTRIBUTE.md`, and every identifier, comment and document using the term                                    |
| changes the branching model or contribution workflow                 | [WORKFLOW.custom.md](./WORKFLOW.custom.md), and `CONTRIBUTE.md`                                                               |
| establishes a new convention, or hits a new gotcha                   | [Code style](#code-style) / [Gotchas and known issues](#gotchas-and-known-issues)                                             |
| resolves one of the known issues listed below                        | remove it from [Gotchas and known issues](#gotchas-and-known-issues)                                                          |

Any C# sample added to a README must compile against the current API. Check it in a scratch project (or a throwaway test) before committing.

## Project

Limits a child's screen time on a Windows PC, with rules that are set on the PC or come from one of the child's devices in Google Family Link. See [README.md](./README.md). It is MIT licensed, is not published anywhere yet, and targets `net10.0` (`net10.0-windows` where Windows is needed), built with the .NET 10 SDK.

Template: dotnet from ofzza/.templates @ v0.1.0-alpha.3

## Branching and commits

See [WORKFLOW.custom.md](./WORKFLOW.custom.md).

## Layout

```
FamilyLinkWindows.slnx     Solution (slnx format): /src/, /tests/ solution folders
Directory.Build.props      Settings of every project: the version, and only Playwright's Windows files are copied
global.json                Selects the test runner that xUnit v3 needs
src/                       Library and application projects, one directory per project
tests/                     Test projects, one per tested project (<Project>.Tests)
assets/                    The icon, and the script that makes its Windows files. Never edit those by hand
installer/                 The installer (Inno Setup), and the script that makes it and the zip
.github/workflows/         GitHub Actions: ci.yml tests, and release.yml makes a draft of a release for a tag
.github/release-text.sh    Writes the text of a release, and checks that its tag fits
.github/dependabot.yml     Weekly dependency updates
.vscode/extensions.json    Recommended VSCode extensions: C# Dev Kit, TODO Highlight
.gitattributes             Pins text files to LF on every platform
README.md                  User documentation
CHANGELOG.md               What is new for parents in each version, also the text of a release
THIRD-PARTY-NOTICES.md     The parts from others with their licences, which the program brings along
WORKFLOW.md                How work is done here, generated by the ig-repo skill
WORKFLOW.custom.md         This project's own workflow rules: branching and commits
CONTRIBUTE.md              Contributor guide: reporting issues, workflow, branching, architecture and glossary
```

Each new project gets its own directory under `src/` or `tests/`, named after the project (`src/<Project>/<Project>.csproj`), is registered in the matching solution folder of `FamilyLinkWindows.slnx`, and gets its own `README.md`. Keep the file-level layout in that README rather than in this tree.

## Commands

- `dotnet build FamilyLinkWindows.slnx`: builds everything.
- `../DotNetSelfManagedService` has to be checked out next to this repository, as a project refers to it by path.
- `dotnet test --solution FamilyLinkWindows.slnx`: runs every test project. A single project: `dotnet test --project tests/<Project>.Tests`.
- `installer/build.ps1`, on Windows: makes the installer and the zip in `installer/out/`. It installs nothing.
- `bash .github/release-text.sh v<version>`: shows the text of a release, and changes nothing.

## Testing

xUnit v3 (`xunit.v3`, `xunit.runner.visualstudio` and `Microsoft.NET.Test.Sdk`), with `using Xunit` as a global `<Using>` in each test project.

- Each tested project gets its own test project, `tests/<Project>.Tests`, referencing it with a `ProjectReference`.
- Test methods are named as a sentence split by underscores: `Subject_Behaviour` / `Subject_Behaviour_AndMore`, e.g. `AnEmptyInput_ProducesNothing`.
- Tests carry comments explaining _why_ they exist when the name does not: a regression, an edge case, or a test guarding a gotcha (link it: `See AGENTS.md › <gotcha title>`).
- A test in a real browser derives from `BrowserTest`, has a class of its own, so that they run at the same time, and is marked `[BrowserFact]`. It answers every request itself: no test may reach Google.
- No test may install the program or change Windows on a developer's PC. Those only run on GitHub (`GITHUB_ACTIONS`).
- Tests must be deterministic across machines and runtimes: use `CultureInfo.InvariantCulture`, never an unseeded `System.Random`, and never depend on the current time, the time zone or `Environment.NewLine`.

### Testing on Windows from WSL

- Tests marked for Windows are skipped on Linux, so run both. Copy both repositories, without `bin` and `obj`, next to each other into `.workflow/.temp/<topic>/build/`, and build and test there with `powershell.exe -NoProfile -Command "dotnet test --solution FamilyLinkWindows.slnx -c Release"`. Build in a copy for Linux too, as both would share `obj` otherwise.
- `dotnet publish src/FamilyLinkWindows -c Release -o <topic folder>/app` makes the program for a test by hand in the virtual machine.
- On Linux, never set `TMPDIR` to a long path for `dotnet test`: its pipes go there, and their paths can have 108 characters at most.

## Code style

There is no `.editorconfig` in this repository. Follow the surrounding code.

- 2-space indentation in C# and MSBuild/XML. File-scoped namespaces matching the folder. `ImplicitUsings` and `Nullable` enabled in every project.
- Classes are `sealed` unless designed for inheritance. Use `record`s for data, and `static` for stateless helpers. Prefer collection expressions (`[]`, `[a, b]`), `with` expressions, and expression-bodied members where short.
- Always pass `StringComparer.Ordinal` / `StringComparison.Ordinal` (or another explicit comparison) to string comparisons.
- XML doc comments (`<summary>`, `<remarks>`, `<see cref>`, `<inheritdoc />`) on public members, and on non-obvious private ones. Comments are full sentences explaining _why_, not _what_.
- MSBuild files: every non-obvious choice gets an explanatory `<!-- -->` comment saying what it does, and why the obvious alternative is wrong.
- Prose in READMEs and comments uses British spelling (serialise, initialiser, behaviour).

## Gotchas and known issues

- **Line endings are pinned to LF by `.gitattributes`.** Without it, a Windows checkout (`core.autocrlf=true`, the default on GitHub's Windows runners) converts text files to CRLF, and anything comparing against file contents or multi-line literals behaves differently per platform.
- **A project not listed in `FamilyLinkWindows.slnx` is invisible to CI.** `dotnet build` and `dotnet test` run against the solution, so add every new project to it (`dotnet sln FamilyLinkWindows.slnx add <path> --solution-folder <src|tests>`).
- **xUnit v3 needs the Microsoft.Testing.Platform runner**, which `global.json` selects. Without it, `dotnet test` fails on the .NET 10 SDK. With it, the solution is passed as `--solution <path>`, not as a bare argument.
- **Family Link keeps listing schedules as on after they are switched off.** `appliedTimeLimits` shows a device's bedtime and school time even then. Only a change for today, or else the weekly switch, says whether one applies.
- **Google's answers are not documented, and are lists without names.** `src/FamilyLink.Reader/README.md` describes what is known. Anything unknown has to be refused with its place, never skipped, and never shown. `ChangedAnswerTests` replaces every part of an answer to make sure of it.
- **Use `net10.0`, not `net10.0-windows`,** so that the tests also run on Ubuntu. Only the two apps are an exception. Code that needs Windows is marked with `SupportedOSPlatform`.
- **`dotnet sln add` also adds the projects that a project refers to,** so it adds `DotNetSelfManagedService` to the solution. Remove it again.
- **The version in `LastRules.cs` has to change with the form of the rules** in `FamilyLink.Core`. An old file would otherwise be read without what is new, and rules would be missing until the next read.
- **The event log is readable by everybody on the PC,** a child included. The services never write ids, children, devices or anything from an answer there. Only the decider names Windows accounts.
- **The user of the reader has to be hidden before it is created.** A sign-in screen that is already open shows a new user at once.
- **`WindowsReaderUser.Mark` and the names of the user and of the services must not change.** A user is only ever changed or deleted when it has that description, so an installed one would be left behind.
- **`--setup` of the installed program cannot open the Google sign-in,** as it belongs to the user of the reader. It only knows what the services leave in `last-rules.json`, `family.json` and `decider.json`.
- **The decider never starts programs from the directories of the reader,** as it has full rights, and the user of the reader can change what is there. It only keeps `decider.json` there.
- **Everything that the program keeps belongs into its own directories, and not into the registry.** That only holds what Windows itself looks up there: the name of the notifications, the source of the event log, and that the user of the reader is hidden.
- **`Decision.Key` must not contain a time that moves,** such as the used time, or the event log would get an entry every few seconds.
- **The used time is only touched when the rules are known.** Without them, nobody knows at which hour the day begins, and it would start from zero at midnight.
- **No test may mute the PC,** so none may start the child's app with `--mute`. Tests use a stand-in for `ISessionPrograms`.
- **The child's app belongs to nobody but the child.** It runs with the child's rights, and the child can end or replace what it shows. Nothing may depend on it or trust it. The one exception is whether somebody is at the PC, which only pauses the count of the used time. The decider reads nothing but two characters from it, and without a report, the time counts.
- **The build of `FamilyLinkWindows` puts the apps into `child-app/` and `parent-app/`,** with a target in its project file and not with a `ProjectReference`, as they need Windows. Everything that works without Windows belongs into `FamilyLinkWindows.Messages` or `FamilyLinkWindows.Management`. The driver of the browser is left out of `parent-app/`, so the parent's app can never read Family Link itself.
- **What a parent can do belongs into `FamilyLinkWindows.Management`,** and not into `Setup.cs` or a window, as `--setup` and the parent's app have to offer and refuse the same.
- **Change settings only with `Settings.Change` or `InstalledReader`,** which read the file again first. The window for changes can be open for hours, and would otherwise undo what `--setup` or another parent has changed since.
- **The parent's app without approval can only read.** Its pipe allows nothing else, and the decider must never read from it. Changes only happen in the window that Windows has approved.
- **Only `RuleSources` knows where a rule comes from.** Everything after it gets one `ScreenTimeRules`. So never ask for a source when deciding, locking or counting, and never read rules from `KnownRules` of the reader without it.
- **Family Link is optional,** and no text, problem or question about it may reach a parent who does not use it. Ask `Settings.UseFamilyLink` and `Assignment.TakesFromFamilyLink`. Without the first, the reader must not start a browser.
- **The words of a week are also the form in `settings.json`,** so `WeekText` has to go on reading everything that it has ever written.
- **Who is at the PC is `SessionUser`, and not who runs the program,** as a parent with a standard account approves with the password of an administrator.
- **`Notifications.cs` and `TrayIcon.cs` of the child's app are also compiled into the parent's app.** To look at the windows of that one, start it with `--check <folder>`, which draws them into pictures.
- **The installer only runs `--install` and `--uninstall`.** Whatever installing needs belongs into the program, so that both ways do the same. Only getting .NET is its own, as the program does not start without it.
- **The names of the installer must not change:** the `AppId` and the folder in `installer/FamilyLinkWindows.iss`, and the same in `InstallerEntry.cs`. Windows would otherwise list the program twice, or go on listing it after `--uninstall`.
- **Inno Setup is fixed to one version with its checksum** in `installer/build.ps1`, as what it makes runs with full rights on other PCs. Dependabot does not see it.
- **`DotNetSelfManagedService` is fixed to one commit** in `ci.yml`, for tests and releases. When this project needs something newer from there, push that first, and then change the commit. What is checked out on a PC can be newer, so tests can pass there and fail on GitHub.
- **A new version needs a section in `CHANGELOG.md`, and a new package a line in `THIRD-PARTY-NOTICES.md`.** `ReleaseTests` fails otherwise. That is also so for an update by Dependabot that brings a new library along.
- **A published release can never be changed,** as releases are immutable on GitHub. Never push a tag or publish a draft without the user's yes for that version.
- **`ChildAppNames.NotificationId` and `ParentAppNames.NotificationId` must not change,** as Windows keeps for it whether an account allows urgent notifications.
- **No test may lock a session,** as that would disconnect whoever runs it. Tests use a stand-in for `IWindowsSessions`, and only list the real sessions.
- **`--setup` has to work without Family Link and without the reader,** as many a parent uses neither, and the others have to give extra time or keep the last known rules for longer just then. So only what the reader has to know may start it again, and everything else uses `ChangeForDecider`. The browser is only opened when something has to be read.
- **Extra time is not bonus time.** Bonus time comes from Family Link and does not count as used time. Extra time is given on the PC, only puts off the lock, and counts. It stays in the settings after its end, so always ask `KnownRules.ExtraEnds`.
- **While the rules are disabled, the used time is not known.** It is not counted then, so anything about the daily limit must not look as if it could be reached.
- **App usage arrives late.** Settings and locks show up within seconds, but per-app usage has been seen to lag by about 40 minutes.
- **Never write a parent's Google cookies or tokens anywhere.** Requests run inside the signed-in browser page, so the code never needs to copy them. Never commit real account ids, device ids, names or captured answers either.
- `.gitignore` ignores `.vscode/` but re-includes `settings.json`, `tasks.json`, `launch.json` and `extensions.json`. Any other `.vscode/` file must be re-included there before it can be committed.
- **`*.gitignore.*` files and `*.gitignore/` directories are local-only** (e.g. `TODO.gitignore.md`), a convention for keeping scratch files next to the code. `.gitignore` ignores them, so never commit them. They are for your own local notes: an agent's working files still go under `./.workflow/.temp/<topic>/` (see [WORKFLOW.md](./WORKFLOW.md) › "Working files").

## Continuous integration

`.github/workflows/ci.yml` runs on every pull request targeting `master` or `develop`, and on every push to either. It runs on an `[ubuntu-latest, windows-latest]` matrix with `fail-fast: false`. It checks out `DotNetSelfManagedService` next to this repository, at a fixed commit. Steps: `dotnet restore FamilyLinkWindows.slnx` → `dotnet build -c Release --no-restore` → `installer/build.ps1`, only on Windows → `dotnet test --solution FamilyLinkWindows.slnx -c Release --no-build`. In-progress runs are cancelled only for pull requests, never for `master`.

`.github/workflows/release.yml` runs for every tag `v*`. It checks the tag, runs `ci.yml`, and makes a draft of the release with the installer that the tests have installed, and the zip. Only its last job can write to the repository. How to make a release is in [CONTRIBUTE.md](./CONTRIBUTE.md#making-a-release).

`.github/dependabot.yml` opens weekly NuGet and github-actions updates against `develop`. All NuGet updates are grouped into one pull request. New major versions of packages are left out, as a person decides on those: for now, everything stays on .NET 10 (LTS).

**A workflow alone does not block merges.** To make it mandatory, set up branch protection on `master` / `develop` in the GitHub repo settings, with `CI / ubuntu-latest` and `CI / windows-latest` as required status checks. That is a repo setting, not a file in this repository.

---

## Workflow

Follow the workflow defined in [WORKFLOW.md](./WORKFLOW.md).

@WORKFLOW.md
