# Plan

**Status:** the outline and part 1 were approved on 2026-12-25.

## How we work

One part at a time: plan it, implement it, test it on Windows, then decide what comes next. Only the next part is planned in detail. Tests that install a service, add a user or lock a session run in a throwaway virtual machine, never on the parent's own PC. They are run by hand, with scripts that do as much as possible. Everything else is tested automatically in the repository.

Each part tests an assumption or gives something usable, and the riskiest assumptions come first. After each part, the outline below is revised.

## Outline

| #   | Part                                                                                                                                                            | What it proves or gives                                                      | State   |
| --- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------- | ------- |
| 1   | [Spike: hidden browser in a service](#part-1-spike-hidden-browser-in-a-service)                                                                                 | The design works at all                                                      | Done    |
| 2   | [Spike: lock from a service](#part-2-spike-lock-from-a-service): lock a chosen account's session, lock it again after a sign-in, start a program in its session | The PC can be controlled as specified                                        | Done    |
| 3   | [`DotNetSelfManagedService`](#part-3-dotnetselfmanagedservice): service or command line, install, uninstall, start, stop, restart, status                       | A reusable base for the service                                              | Done    |
| 4   | [Service in dry run](#part-4-service-in-dry-run): configurable account, child and device, read rules, saved for offline use, log of what it would do            | First real version, safe to leave running                                    | Done    |
| 5   | [Locking](#part-5-locking) for the parent's locks, downtime and school time, with warnings, the grace period and the child's app                                | First usable version                                                         | Done    |
| 6   | [Parent's app](#part-6-parents-app): more time in `--setup` first, then state, settings, Google sign-in and more time in a window                               | Settings without editing files                                               | Done    |
| 7   | [Time on the PC and the daily limit](#part-7-time-on-the-pc-and-the-daily-limit)                                                                                | The daily limit works                                                        | Done    |
| 8   | [Ask a parent](#part-8-ask-a-parent), with a PIN                                                                                                                | A parent can grant time and extend the grace period from the child's session | Dropped |
| 9   | [Releases](#part-9-releases): an installer with windows, and a workflow that makes it and the program for x64                                                   | Others can get and install it without a terminal                             | Built   |
| 10  | [Rules on the PC](#part-10-rules-on-the-pc), with Family Link as an option                                                                                      | The application works without a Google account                               | Current |

Until part 6, settings are in a file, and the Google sign-in is started from the command line. Locking is off until a parent switches it on for an account.

## Part 1: Spike: hidden browser in a service

**Status:** done on 2026-12-26: all questions are answered with yes. How many weeks a sign-in lasts is still unknown, see the open points.

**Goal:** find out whether a Windows service under its own limited account can read Family Link through a hidden browser, and keep the sign-in alive. Serves must-haves 2, 3 and 21 of the specification.

**Questions to answer**

1. Does Edge start hidden, in a service, under a limited account?
2. Can a parent sign in to Google in a visible window that uses that account's browser profile?
3. Can the service then read Family Link with that sign-in?
4. Does the sign-in survive more than 2 hours, a night, and a restart of the PC?
5. Is the profile unreadable for a standard Windows account?

**Account:** a separate local Windows user made for the service, "the service user" below. Rejected: the account Windows creates for each service, as showing the sign-in window as that account needs a fragile workaround.

**Where:** in a throwaway Windows 11 virtual machine, so that the parent's own PC gets no extra users or services. It runs in Hyper-V, with a virtual TPM. Rejected: Windows Sandbox, as it loses everything when it is closed, which makes question 4 hard to test.

**Steps**

1. Build a small service in `./.workflow/.temp/spike-browser-service/`, reusing the reading code of the first probe. It reads every 5 minutes and logs only the time, the status and error details, never names, ids, usage or cookies.
2. Write three PowerShell scripts, to be read and then run by hand in an administrator window:
   - `install.ps1` creates the service user with a random password, copies the program to `Program Files`, creates a data folder that only the service user, administrators and Windows can open, and registers the service;
   - `sign-in.ps1` stops the service, sets a new random password, opens the visible browser as the service user, and starts the service again once the browser is closed;
   - `remove.ps1` removes everything the other two created, including the service user and its files.
3. The scripts never show or save a password. Windows itself keeps the service's password, as it does for every service that runs under a user account.
4. Run it for at least 24 hours, including a restart of the virtual machine.
5. Write the answers here, revise the outline, run `remove.ps1` and delete the folder.

**Changes to the virtual machine:** one local user, one service, one folder in `Program Files` and one in `ProgramData`. Installing is asked for separately, once the scripts can be read. The spike cannot lock anything.

**Works when** questions 1 to 5 are all answered with yes.

**If it does not work**

- The visible sign-in fails: try opening the window from a privileged service, into the parent's session.
- The browser does not run in a service: run it in the parent's or the child's session instead, which means going back to must-have 3.
- The sign-in does not last: go back to the specification, as must-have 21 would lock the PC too often.

**Documentation and tests:** none in the repository, as nothing in it changes. The results are recorded here.

**Findings so far**

- Questions 1 to 3: yes, on 2026-12-25 in the virtual machine. Edge starts hidden in the service (Windows session 0) under the limited user, a parent can sign in to Google in a visible window that uses its profile, and the service then reads Family Link.
- Question 4, first part: yes. 46 reads in a row worked over 3 hours and 46 minutes, without a gap or an error, so the hidden browser renews the sign-in past the 2-hour mark. It also passed a restart of Windows: the service came back by itself after 18 seconds, still signed in. It then lasted the night: 214 reads over almost 18 hours and two restarts, without an error.
- Question 5: yes. A standard user could not open the data folder, change the program, or stop the service or its process. The service user is not offered on the sign-in screen.
- Windows keeps a user's files open for a while after its last program has ended. Removing the service user has to wait for that, or finish after a restart.
- Resetting a Windows user's password makes everything its browser profile had encrypted unreadable. So every sign-in starts with a fresh profile, and nothing may reset the password between sign-ins.

**Open points**

- [x] The kind of account the service uses: a separate local user.
- [x] Hyper-V virtual machine or Windows Sandbox: Hyper-V.
- [x] A new package, only for the spike: Microsoft's `Microsoft.Extensions.Hosting.WindowsServices`, to run as a service. Approved.
- [x] Pitfalls taken from the specification: "Browser in a background service" (works, under its own limited user), "The sign-in is tied to the browser and the PC" (the same browser renews it).
- [ ] Pitfall taken from the specification: "Unknown life of the sign-in". A night and restarts are fine, weeks are not tested.

## Part 2: Spike: lock from a service

**Status:** done on 2026-12-26. The test programs of parts 1 and 2 are kept until the application has taken over their code.

**Goal:** find out whether a service can lock a chosen account's session, keep it locked, and run a program in it. Serves must-haves 9 and 18 of the specification.

**Questions to answer**

1. Can the service lock the child's session while the child is using it, and do open programs survive?
2. When the child signs back in too early, how quickly does it lock again, and what does the child see meanwhile?
3. Can the service start a program in the child's session at sign-in, and again when the child ends it? Can that program show a warning?
4. Do other accounts stay untouched, and can a parent sign in while the child is locked out?
5. Is a standard user unable to stop the service or change its files?

**Two ways to lock, both tested**

- **From outside:** the service disconnects the session, which shows the Windows sign-in screen. Nothing has to run as the child.
- **From inside:** the service starts Windows' own lock command in the child's session, the same as pressing Win+L.

Recommended to begin with: from outside, as the child has nothing to interfere with. The test decides.

**Steps**

1. Build a small service in `./.workflow/.temp/spike-lock-service/`. It runs with Windows' highest service rights (`LocalSystem`), checks the sessions every second, and logs what it does and how long it takes. It does not use Family Link or a browser.
2. The same program, started by the service in the child's session, shows a small window with the time left.
3. Write scripts, to be read and then run by hand in an administrator window:
   - `install.ps1 -Child <account>` registers the service for one account, and refuses an administrator account;
   - `lock.ps1 -Minutes 3 -Method Outside` locks that account for a few minutes, 30 at most, after a one-minute warning;
   - `unlock.ps1` ends it early, `status.ps1` shows the log, and `remove.ps1` removes everything.
4. Run it in the virtual machine, following a checklist, with the `Child` account and a second administrator session.
5. Write the answers here, revise the outline, run `remove.ps1` and delete the folder.

**Safety:** as in part 1, the scripts refuse to run outside a virtual machine. A lock always ends by itself, never applies to an administrator, and is forgotten when the service restarts.

**Changes to the virtual machine:** one service, one folder in `Program Files` and one in `ProgramData`.

**Works when** questions 1 to 5 are answered with yes, and an early sign-in is locked again within about 2 seconds.

**If it does not work**

- Locking is too slow or can be avoided: use the other way to lock, or sign the child out as a last resort, which means going back to the specification.
- No program can be started in the child's session: use a scheduled task at sign-in, and Windows' own message box for warnings.

**Documentation and tests:** none in the repository, as nothing in it changes. The results are recorded here.

**Findings**

All five questions are answered with yes, on 2026-12-26 in the virtual machine.

| Way to lock | Locks after an early sign-in | On average | Slowest |
| ----------- | ---------------------------- | ---------- | ------- |
| Outside     | 12                           | 0.8 s      | 1.1 s   |
| Inside      | 9                            | 0.4 s      | 0.7 s   |

- Every early sign-in was locked again, with one attempt. The child sees the desktop as they left it for less than about a second. Open programs survive.
- When the lock ended, the child could sign in and stay. The parent could sign in all the time.
- To the person at the PC, both ways look the same.
- The window started by itself in the child's session, and came back 1 to 3 seconds after it was closed.
- The child could not stop the service or its process, or change its files.
- The older Windows function to list sessions, `WTSEnumerateSessions`, was refused to a standard user, while `WTSEnumerateSessionsEx` worked.

**Open points**

- [x] The package approved for part 1, `Microsoft.Extensions.Hosting.WindowsServices`, is needed here too. Approved.
- [x] Pitfalls taken from the specification: "The child's app can be ended" (the service starts it again, and locks without it), "Starting an app in the child's session needs high privileges" (works from a service that runs as `LocalSystem`).
- [x] Which way to lock: from outside, as nothing runs as the child that they could block. Rejected: from inside, although it is about 0.4 seconds faster, and trying both in turn.
- [x] For part 5: programs keep running while the session is locked. Does the sound of a video or game keep playing? Moved to the open points of part 5.
- [x] Hyper-V's enhanced session is a remote connection, where disconnecting behaves differently from a real PC. The checklist has to use the basic session.

## Part 3: `DotNetSelfManagedService`

**Status:** done on 2026-12-26. All six steps are built and tested in the virtual machine.

**Goal:** a small library that lets one program run as a Windows service or from the command line, and manage itself as a service. It knows nothing about Family Link. Serves must-haves 14 to 17 of the specification.

It is built in six steps, in the order 3.1, 3.4, 3.2, 3.3, 3.6, 3.5, each planned, built and tested before the next:

| Step | Gives                                                                                                             | State |
| ---- | ----------------------------------------------------------------------------------------------------------------- | ----- |
| 3.1  | One program, as a service or from the command line, with install, uninstall, start, stop, restart and status      | Done  |
| 3.2  | Asks for administrator approval, copies itself to `Program Files`, updates an installed version, never runs twice | Done  |
| 3.3  | The author chooses the account of a service: full rights, limited, or one that the program provides               | Done  |
| 3.4  | Several instances of one service, under different names. Built before step 3.2                                    | Done  |
| 3.5  | Several services in one program, each with its own settings                                                       | Done  |
| 3.6  | `--help` shows what a program offers. Built before step 3.5                                                       | Done  |

Step 3.4 was added on 2026-12-26 for other programs that use the library. FamilyLinkWindows does not need it, and waits for it. The library leaves creating the browser's user, asking for a password and showing the sign-in window to FamilyLinkWindows. From step 3.2 on, the details are in the plan of `../DotNetSelfManagedService`.

### Step 3.1: one self-managed service

**Status:** done on 2026-12-26. All 49 tests passed in the virtual machine, including installing and removing a real service, and the example came back by itself after a restart of Windows.

**Repository:** `../DotNetSelfManagedService`, created with the `ig-repo` skill from the .NET template, like this one. It holds the library, its tests, and a small example program.

**How a program uses it**

```csharp
return await ServiceProgram.RunAsync(args, new()
{
  Name = "example",
  DisplayName = "Example service",
  Description = "Shows how a self-managed service works.",
}, builder => builder.Services.AddHostedService<Worker>());
```

**Behaviour**

- Started by Windows as a service, or by hand without a management flag: runs the program's work. Ctrl+C ends it when run by hand.
- `--install`, `--uninstall`, `--start`, `--stop`, `--restart`, `--status`: does only that, says what happened, and ends. The exit code is 0 when it worked, and not 0 when it failed.
- `--install` starts the service with Windows from then on, and right away. `--uninstall` stops it first.
- Two management flags at once are refused.
- Without administrator rights, changing anything fails with a clear message. Asking for approval comes in step 3.2.
- On anything but Windows, running by hand works, and the management flags say that the system is not supported yet.

**Design**

- Targets plain `net10.0`. The code that decides what to do is separate from the code that talks to Windows, which sits behind one internal interface.
- The decisions are tested automatically on every system, with a stand-in for Windows.
- The Windows code is tested by installing, starting, stopping and removing a real service. Those tests are skipped unless they are switched on, so that they never run on a developer's PC by accident. They run in the virtual machine, and later in CI.

**Works when** the example program can be installed, restarted with Windows, stopped, started and removed in the virtual machine, using only its own flags.

**Documentation and tests:** a README with the example and all flags, the tests above, and the Glossary terms the library introduces.

**Decisions**

- **Creating and removing services:** by calling Windows directly. Rejected: `sc.exe`, as its errors are text in the PC's language, and a service user's password would show on its command line.
- **A program's own arguments given with `--install`:** kept, and passed to the service each time it starts. The README warns against putting secrets there. Rejected: refusing them.
- **Name of the entry point:** `ServiceProgram`. `SelfManagedService` would clash with the namespace `Ofzza.SelfManagedService` in other `Ofzza` projects.
- **Dependency:** the library is built on `Microsoft.Extensions.Hosting.WindowsServices`.

## Part 4: Service in dry run

Split into five steps, each planned when the one before it is done:

| Step | What                                                                                        | State    |
| ---- | ------------------------------------------------------------------------------------------- | -------- |
| 4.1  | [Reading and dry run by hand](#step-41-reading-and-dry-run-by-hand), with `--setup`         | Done     |
| 4.2  | [Saved rules and the grace period](#step-42-saved-rules-and-the-grace-period)               | Done     |
| 4.3  | [The reader as a service](#step-43-the-reader-as-a-service), with a Windows user of its own | Done     |
| 4.4  | [The decider](#step-44-the-decider)                                                         | Done     |
| 4.5  | The other accounts for the browser                                                          | Deferred |

### Step 4.1: reading and dry run by hand

**Status:** done on 2026-12-27.

**Goal:** a parent signs in and chooses whom to follow, and the program shows what it would do. It installs nothing and locks nothing. Serves must-haves 2, 4, 5, 6, 10, 13 and 15 of the specification.

**Projects**

- `src/FamilyLink.Reader`: opens the browser profile, reads Family Link inside its page, and turns the answer into the rules of `FamilyLink.Core`. Takes over the code of the first probe.
- `src/FamilyLinkWindows`: the program, with `--setup`, the settings and the dry run. Built on `DotNetSelfManagedService`, through its relative path.
- A test project for each.

**Decisions**

- **Where it keeps things by hand:** in `%LOCALAPPDATA%\FamilyLinkWindows`. Rejected: the current directory, as the parent's Google session could end up in a synced folder or a repository.
- **An answer that is not fully understood** counts as "the rules cannot be read". The message says which part was not understood, without anything from the answer itself. Rejected: using the rest, as a missing bedtime would look as if there were none.
- **Settings** are in one file, `settings.json`: a list of assignments, how often to read (every 5 minutes, at least 1), and which browser to use. An assignment holds a Windows account, a child, the followed device, and a switch for each kind of restriction, with school time off. Until part 6, the switches are only changed in the file.
- **`--setup`** signs in when that is needed, then lists the assignments, and adds, changes or removes one by number. It lists the Windows accounts, and warns when the child's is an administrator, as the child could then remove the program. Rejected: refusing it. It can sign in again with another Google account.
- **When no window can be opened**, as over SSH, `--setup` says that signing in has to be done at the PC. Nothing else is done for SSH: the rest works there or not.
- **The sign-in** opens a normal browser window without automation, as Google often refuses automated ones. Afterwards the program reads once, to check that it worked.
- **Browser:** Edge, as every Windows PC has it and part 1 has tested it in a service, or Chrome when the settings say so.
- **The daily limit** is shown, but not applied, as the time on the PC is only counted from part 7 on.
- **`--install`** is refused until step 4.3, with a message.
- **CI** also checks out `DotNetSelfManagedService`, from its `develop`. Rejected: publishing a preview to NuGet now.
- **New package:** `Microsoft.Playwright`, which controls the browser that is already installed. Approved on 2026-12-27.

**Fragile**

- Everything relies on Google's private interface. We live with that, and make sure to notice a change as early as possible: by not accepting anything unknown, and by naming the place.
- A change to the library's `develop` can break CI here. Accepted, as both are worked on together.

**Tests and documentation**

- Google's answers are tested with invented ones, which contain no real ids or names: every kind of rule, changes for today, locks, bonus time, and answers that are cut off or changed. Each part of an answer that the rules depend on has a test in which it is missing or different.
- `--setup` is tested with a stand-in for the terminal, the browser and the Windows accounts.
- Updated: `README.md`, a README for each new project, `AGENTS.md`, and the glossary with these terms:
  - **Followed device**: the child's Family Link device whose rules the PC applies.
  - **Assignment**: a Windows account, with the child and the followed device it belongs to.
  - **Dry run**: running without locking anything, and only showing what would happen.

**Built on 2026-12-27**, and tried in the virtual machine with a real account: a lock, bedtime, bonus time and an unlock during bedtime each showed up at the next read. What came up:

- Google writes type `3` when a parent unlocks in the app during bedtime. The first probe did not know it. Found in HAFamilyLink. Unlocking during bedtime worked on our own account.
- A change made yesterday still counts after midnight, as last night's bedtime runs until morning. The first probe dropped it at midnight.
- Family Link is asked for less: app usage is only read by `--setup`, for the names of the devices.
- `--setup` also shows the email address of a child, as two of them can have similar names.
- The PC's time zone decides when the hours apply. The virtual machine was set to Pacific time, so its bedtime was 9 hours off. See the open points below.
- The tests run the real script in a hidden Edge and answer in Google's place, so a change to the script is noticed without an account.

**Works when**, on the parent's PC, `--setup` finds the children and their devices, and the dry run shows a change made in Family Link, such as a lock or another bedtime, at the next read.

### Step 4.2: saved rules and the grace period

**Status:** done on 2026-12-27.

**Goal:** when the rules cannot be read, the last known ones keep applying for a while, and then the PC would lock. Still a dry run by hand. Serves must-haves 8 and 21 of the specification, and settles the pitfall "The time zone moves the rules".

**Decisions**

- **Two reasons.** "Offline" is when Family Link cannot be reached. "Needs a parent" is everything else: the sign-in has expired, the answer is not understood, the browser does not start, or the followed device is gone.
- **A reason that needs a parent stays** until a read works again, also when the PC goes offline afterwards. Rejected: the latest reason counts, as unplugging the network could then turn a short grace period into an unlimited one.
- **The start** is the first failed read, and is kept when the reason changes or the program restarts.
- **Rules that were never read** restrict nothing until the first successful read, as setup is not finished before that. Rejected: locking, as a mistake during setup would lock the PC at once.
- **The end** would lock, whatever the last known rules say, until a read works again.
- **Each assignment has a grace period of its own**, as Family Link can fail for one child only.
- **Extending** is not part of this step: it comes with the parent's app and the PIN. Rejected: adding it to `--setup` now, as nothing locks before part 5.
- **After a failed read**, it tries again every minute, or sooner if the setting says so.
- **What is saved:** `last-rules.json`, next to the settings: for each assignment, the rules of its device, when they were read, when reading first failed, and whether a parent is needed. No names, and nothing about the sign-in. It is only written when something in it changes, or once an hour.
- **Another child or device** starts without saved rules. So does a file that is damaged or from another version, with a message. The child cannot change the file.
- **Settings:** `gracePeriod` with `offlineHours` and `needsParentHours`, both 24, from 0 to 8760, or `null` for unlimited.
- **Time zone:** `timeZone` in the settings. `--setup` shows the one of Windows and asks whether it is right. Otherwise the parent types a part of its name, such as a city, and chooses from what matches. It can be changed there later. Without one, the program asks to run `--setup`. When Windows uses another one, the dry run says so when it starts.
- **Where:** the rules about grace periods go into `FamilyLink.Core`, without a clock or files. Saving goes into `FamilyLinkWindows`.

**Limits:** the grace period relies on the clock of the PC. Windows only lets administrators change it.

**Tests and documentation**

- Grace periods: both reasons, changing between them in both directions, the exact end, unlimited, zero, a restart, a successful read, and rules that were never read.
- The saved rules survive being written and read with every kind of rule in them, and a damaged file is noticed.
- The time zone in `--setup`, and that the time zone of Windows makes no difference afterwards.
- Updated: the READMEs, and the glossary with **Grace period**: how long the last known rules keep applying when they cannot be read.

**Built on 2026-12-27**, and tried in the virtual machine with a real account: the time zone, an outage, the same end after starting again, and the recovery. The end of a grace period was only tested automatically. What came up:

- Without a network, the hidden browser keeps running between the attempts. Starting it takes about 8 seconds, which would happen every minute otherwise.
- The browser's error page could interrupt the next attempt, so a failed attempt is followed by a fresh page.
- While reading fails, only changes are shown, not every attempt.

**Works when**, in the virtual machine, unplugging the network shows the last known rules with the end of the grace period, that end is the same after starting the program again, a short grace period ends in "would lock", and plugging the network back in returns to normal within a minute.

### Step 4.3: the reader as a service

**Status:** done on 2026-12-27.

**Goal:** the program can be installed, reads Family Link in the background under a Windows user of its own, is set up with `--setup`, and can be uninstalled again. It still locks nothing. Serves must-haves 3, 14, 15 and 17 of the specification.

**Agreed for steps 4.3 and 4.4** on 2026-12-27:

- Two services: the **reader** runs the browser with few rights, and the **decider** decides with full rights.
- The reader passes the rules on through a file in the protected directory of the services. Only the reader writes it. Rejected: a direct connection, which needs its own protocol while the rules would still have to be saved.
- Every attempt to read leaves a sign of life in that file, so that the decider notices a reader that has stopped.
- `--install` comes first, then `--setup` in a terminal with administrator rights. Until then, nothing is restricted. Rejected: `--install` asking everything, as a sign-in that fails halfway leaves it unclear what is installed.
- What the services do is in the Windows event log, whenever it changes, and in `--setup`. Rejected: a text file, as a service with full rights should not write where a limited user can change files.

**Decisions**

- **Definition:** a `ProgramDefinition` from the start, with the service `reader`, as the library refuses an update from one service to several. The services cannot be installed separately.
- **The user** is called `FamilyLinkWindows`: standard, with a random password that is only passed to Windows, and not offered on the sign-in screen. Its description marks it as created by this application. If a user of that name exists without the mark, installing fails. With the mark, it is used again. Created in `getAccount` of `ServiceAccount.Custom`.
- **An update** keeps the user, the sign-in and the settings.
- **Settings** are in `settings.json` in the shared directory, the browser profile, `last-rules.json` and `family.json` in the working directory of the services. By hand, everything stays in `%LOCALAPPDATA%\FamilyLinkWindows`, with its own settings and sign-in.
- **`family.json`** holds the children, their addresses and devices, for `--setup`. The reader writes it when it starts, and then once a day. Only the reader can open the sign-in, so `--setup` cannot read Family Link itself.
- **`--setup`** sets up the installed service when there is one, and otherwise what runs by hand. Without administrator rights, it says what is needed and changes nothing. After each change, it restarts the reader and waits for its first read, for up to 2 minutes.
- **Signing in** follows `sign-in.ps1` of part 1: stop the reader, set a new random password for the user and the service, delete the browser profile, open the window as that user, wait until it is closed, and start the reader. Every sign-in starts from scratch, as the new password makes the old one unreadable.
- **The user of the browser** is never offered as a child's account.
- **The event log** gets a source of its own when installing, as a limited user cannot register one. The reader reports there when it starts, and when reading fails or works again. It never writes names, ids or anything from an answer.
- **`--uninstall`** stops everything that runs as the user, and deletes the browser profile at once. It asks about the settings, see must-have 17. Windows only lets go of the user's own folder after a restart, so it switches the user off, and leaves a single task for the next start of Windows that deletes the folder, the user and itself. Running `--uninstall` again after the restart does the same if needed, or says that everything is gone.
- **Must-have 17 changes:** the sign-in is always deleted, as a new installation could not read it anyway.

**Fragile**

- The task at the next start of Windows is new and not tried yet. The simpler alternative is to ask the parent to run `--uninstall` again after the restart. Settled by the tests in the virtual machine: if it is not reliable, the simpler way stays.

**Changes to a PC:** one user, one service, one source in the event log, a folder in `Program Files` and one in `ProgramData`, and after `--uninstall` a task until the next restart. So it is only installed in the virtual machine and on GitHub, never on the parent's own PC.

**Tests and documentation**

- Without Windows: the reader's loop, both files, what `--setup` does with and without administrator rights, and the order of the steps when signing in and uninstalling, each with a failure in between.
- On GitHub and in the virtual machine, with real services: installing, updating, uninstalling and installing again. The user is standard and marked, another user of that name is left alone, the reader starts and reports that nobody has signed in, and nothing is left behind except the user's folder until the restart.
- By hand in the virtual machine: the sign-in, `--setup`, what `Child` can open or stop, a restart, uninstalling and the restart after it.
- Updated: the READMEs, `AGENTS.md`, and the glossary with **Reader**: the service that reads Family Link through the browser, with few rights.

**Works when**, in the virtual machine, a parent installs it, signs in and sets it up, the event log and `--setup` show that it reads, it still does after a restart, `Child` can neither open its files nor stop it, and after `--uninstall` and a restart nothing is left.

**Built on 2026-12-27**, and tried in the virtual machine with a real account: installing, signing in, `--setup`, the event log, a restart, uninstalling and the restart after it. What came up:

- The task at the next start of Windows works: the user, its folder and the task itself were gone afterwards. So it stays.
- `last-rules.json` also says how the last read went, so that `--setup` can show it. Its version is 2 now.
- `--setup` restarts the reader after every change, but only waits for a read when it shows its result: after signing in, and after adding or changing an account.
- `--install` and `--uninstall` refuse arguments that they do not know.
- `Child` could not stop the service, and could see that `main` and `shared` exist, as the library intends. Opening `main` as `Child` was not tried in the virtual machine. The library tests that on GitHub, with a real user.
- The installation test passes on GitHub: another user of that name, installing, updating, uninstalling, installing again and `--purge`.

**Code to start from:** `.workflow/.temp/spike-browser-service/scripts/` (user, rights, sign-in and removal), and `Setup.cs`, `LastRules.cs` and `DryRun.cs` of `FamilyLinkWindows`.

### Step 4.4: the decider

**Status:** done on 2026-12-28.

**Goal:** a second service with full rights decides what the PC would do, from what the reader leaves. It still locks nothing. Serves must-haves 5, 6, 8, 10, 15 and 21 of the specification.

**Agreed** on 2026-12-27, next to what was agreed for steps 4.3 and 4.4 above:

- **By hand, both services run**, in one window, and work through the same files as when installed. Rejected: keeping today's dry run as a third way of working, as mistakes between the two services would only show up once installed.
- **The user of the reader is trusted**, as only an administrator can get at it. So the settings stay in the shared directory. Rejected: a place that only administrators can change, as whoever controls the reader can fake the rules anyway. The PIN will need another place.
- **A file that is damaged or missing** leaves the last good rules in memory in place, and the reader counts as silent. Without any rules, nothing is restricted. Rejected: a copy of its own, as a second saved state can disagree with the first.
- **A time in the future** does not count as a sign of life.
- **A silent reader:** the grace period "needs a parent" starts at its last sign of life. The reader counts as silent after the reading interval plus 10 minutes.
- **After a start, the reader gets 2 minutes to report**, which can be changed. Until then, the last known rules apply, and only a grace period that ended because of the silence does not lock yet. It ends early when the reader reports. Rejected: 10 minutes, as every restart would give that much time while the reader is broken, and no time at all, as a PC that was off for longer than the grace period would lock at every start.
- **The event log** names the Windows account, but never the child, the device or an address.

**Decisions**

- **Definition:** a second service, `decider`, with full rights, listed after the reader. An update from step 4.3 adds it.
- **Setting:** `gracePeriod.readerStartMinutes`, 2 by default, from 0 to 60. With 0, it locks at once.
- **It looks at the files every 5 seconds**, and reads them again when they have changed. So `--setup` only has to restart the reader. It also decides again when the time comes at which something changes.
- **Settings that cannot be used** leave the last good ones in place, with an error in the event log. Without any, nothing is restricted.
- **It writes no files.** A silent reader is only noted in memory, so nothing of it is left when the reader reports again.
- **The event log** gets an entry when the decision for an account changes, when the reader falls silent, and when it reports again.
- **`--setup`** shows for each account what applies now, worked out from the same files with the same code, and whether the decider is running.
- **Where:** the rules about a silent reader go into `FamilyLink.Core`, without a clock or files. `DryRun.cs` is replaced by the decider.

**Limits**

- While the reader is broken and the grace period is over, every restart still gives up to 2 minutes. Accepted.
- After more than the grace period in sleep, the PC would lock until the next read, as the 2 minutes only count from the start of the decider. Rejected: noticing sleep by a jump of the clock, as that is fragile.

**Changes to a PC:** one more service, with full rights. It is only installed in the virtual machine and on GitHub.

**Tests and documentation**

- Without Windows: a silent reader before and after the limits, during the first 2 minutes and with 0, a start after a long time off, an attempt that fails offline, a time in the future, damaged and missing files with and without rules in memory, changed settings, and what is logged, without names.
- Both parts together through real files: what the reader writes is what the decider decides on.
- On GitHub: both services are installed, updated and removed, and the decider reports.
- By hand in the virtual machine: an update from step 4.3, a lock and bedtime in the event log, stopping the reader with a short grace period, a restart after that, and uninstalling.
- Updated: the READMEs, `AGENTS.md`, and the glossary with **Decider**: the service that decides what the PC does, with full rights.

**Works when**, in the virtual machine, a lock in Family Link shows up in the event log as "would lock" at the next read, a stopped reader leads to "would lock" when the grace period ends, and a restart after that gives no more than 2 minutes.

**Built on 2026-12-28**, and tried in the virtual machine with a real account: an update from step 4.3 that kept the sign-in and the settings, a lock, a stopped reader, a restart after that, its repair, uninstalling, and a standard user who is refused access to the reader's directory. Bedtime in the event log was only tested automatically. What came up:

- With a reading interval of 1 minute, the silence was noticed about 11 minutes after the last read. After a restart, the lock came 2 minutes after the decider had started.
- The decider reads both files every 5 seconds, whether they have changed or not, as they are small.
- When the reader loses its file and cannot read Family Link, the decider keeps the rules it has in memory, and their grace period starts.
- By hand, only changes are shown, and no longer a line after every read.
- `last-rules.json` is written after every attempt to read, as that is the sign of life.

**Open points of part 4**

- [x] Step 4.5, the other accounts for the browser: deferred on 2026-12-28, see [Known open issues](#known-open-issues), together with its two open points.
- [x] Windows keeps the profile of a service's account in use until the PC is restarted, even after the service is removed. Deleting the user earlier leaves a folder behind that Windows no longer knows about. So `--uninstall` cannot remove the browser's user and its Google sign-in right away. How to finish that after a restart, and what to tell the parent? See step 4.3.
  - Answered on 2026-12-26, details follow with the plan: the Google sign-in is in the application's own folder, and is deleted right away. Windows removes the user by itself after the next restart. `--uninstall` says so, and can be run again to check that it is gone, or to finish it.
- [x] Split into steps: 4.1 reading and dry run by hand, 4.2 saved rules and the grace period, 4.3 two services, 4.4 the other accounts. Any order is fine (2026-12-26).
- [x] `--setup` signs in, lists the children and their devices, and lets the parent choose by number. It stays as an alternative once the parent's app exists, so that a parent can also act from a remote terminal, such as SSH (2026-12-26). The Google sign-in itself needs a window, so what is possible without one? Everything else, see step 4.1.
- [x] The settings hold several Windows accounts from the start, each following its own child and device. Tested with one child for now (2026-12-26).

- [x] The library has `--purge`, and protected directories for each service. The browser's sign-in and the settings belong there, and `--uninstall` follows must-have 17 (for step 4.3). See step 4.3.
- [x] Does Google name a daily limit for today when the weekly ones are off? Moved to the open points of part 7.
- [x] Pitfall taken from the specification: "The time zone moves the rules". Decided on 2026-12-27, and built in step 4.2: `--setup` shows the time zone of the PC, asks whether it is right, and saves it. Rejected: blocking standard users from changing it, as that changes a policy of the whole PC, and following Windows as it is.

## Part 5: Locking

Split into two steps, each planned when the one before it is done:

| Step | What                                                                                  | State |
| ---- | ------------------------------------------------------------------------------------- | ----- |
| 5.1  | [Locking](#step-51-locking) for each account, off by default, and more time           | Done  |
| 5.2  | [The child's app](#step-52-the-childs-app): warnings, asking for a parent, and muting | Done  |

Rejected: the child's app first, as the riskier piece would come last. Until step 5.2, locking works without a warning, so it is only for the virtual machine.

### Step 5.1: locking

**Status:** done on 2026-12-28.

**Goal:** the decider really locks the accounts for which a parent has switched that on. Serves must-haves 9, 10 and 21 of the specification, and 22 in part.

**Agreed** on 2026-12-28:

- **Locking is switched on for each Windows account**, in `--setup`, and is off by default. So neither a new installation nor an update starts to lock by itself. By hand, the program never locks. Rejected: one switch for the whole PC, as it could not be tried with one child first.
- **An administrator can be locked**, with the warning that `--setup` already gives, but not the account that runs `--setup`. Two administrators who lock each other are not prevented, as Windows' safe mode is a way out. Rejected: never locking an administrator, as the program would do nothing for such a child.
- **More time after the grace period:** `--setup` offers more time, as much as the parent chooses, as often as needed. Rejected: always 24 hours, or only whole hours, as a parent may want to give just 15 more minutes. Rejected: only switching locking off, as that is easily forgotten.

**Decisions**

- **How:** from outside, as found in part 2. The decider disconnects the session of the account, which shows the Windows sign-in screen. Programs stay open. Every session of the account counts, also a remote one.
- **How fast:** the decision is still made every 5 seconds. While an account has to be locked, its sessions are checked 4 times a second, as in the spike, so that an early sign-in is locked again within about a second. Measured on the parent's PC, with 2 sessions: one check takes 0.4 ms, so 4 a second take at most 0.17 % of one of its 16 processors, and nothing while no account has to be locked.
- **Nothing stays locked:** a lock only consists of disconnecting again and again. When the decider stops or is uninstalled, everybody can sign in.
- **A failed attempt** is repeated every second, and reported once in the event log. Problems with one account do not stop the others.
- **Both times can be changed** in `settings.json`, in a group `timing`: `decideEverySeconds` (5, from 1 to 60) and `checkSessionsEveryMilliseconds` (250, from 100 to 5000). `--setup` does not ask about them. The parent's app may offer them later, as advanced settings.
- **Settings:** `lock` in each assignment, off by default, and `extendedUntil` in `gracePeriod`. An assignment that follows another child or device keeps its `lock`.
- **`--setup`** asks about locking when an account is added, with "no" as the default, and has a menu entry to switch it on and off. It says when switching it on would lock the account right now. For the program by hand, it does not ask.
- **More time** is only offered while a grace period runs or has ended. The parent enters minutes, hours or both, such as `15m`, `2h` or `1h 30m`, from 1 minute to 8760 hours, with 24 hours suggested. A number alone means minutes, and the new end is shown before it is saved. It counts from the current end, or from now when that has passed, so adding time again adds up. It applies to every account, and only delays the lock after the grace period: bedtime and a parent's lock still apply.
- **The event log** says "locked" instead of "would lock" for an account that is really locked. Early sign-ins are not logged, as a child could fill the log with them.
- **Where:** finding and disconnecting sessions goes into `src/FamilyLinkWindows`, taken over from the spike, behind an interface, so that everything else is tested without Windows.

**Limits**

- The child is not told why, until step 5.2.
- For up to about a second after an early sign-in, the child sees the desktop.
- The daily limit does not lock before part 7.

**Changes to a PC:** none that stay. It is only tried in the virtual machine.

**Tests and documentation**

- Without Windows: who is locked and who is not, an early sign-in, several sessions, the end of a lock, a failed attempt, switching locking on and off while it runs, no lock by hand, more time before and after the end and several times, both timing settings and their limits, and the refusal for the account that runs `--setup`.
- On Windows: the sessions are listed, without disconnecting any. No test may lock a developer's PC.
- By hand in the virtual machine, with a prepared script, in the basic session: a lock in Family Link, early sign-ins, a restart during a lock, the unlock, the parent signing in meanwhile, the end of a grace period, more time, and uninstalling during a lock.
- Updated: the READMEs, `AGENTS.md` and the glossary, with **Lock**: keeping a Windows account out of its session, by disconnecting it whenever it is in use.

**Works when**, in the virtual machine, a lock in Family Link shows the sign-in screen at the next read, an early sign-in ends within about a second, and the account can be used again after the unlock.

**Built on 2026-12-28**, and tried in the virtual machine with a real account: a lock, early sign-ins, a restart during the lock, the unlock, the parent signing in meanwhile, the end of a grace period without a network, 5 more minutes and the lock after them, the recovery, and uninstalling during a lock. All of it worked. What came up:

- An early sign-in was locked again within about a second, also after a restart. Open programs stayed open.
- `--setup` used to end when Family Link could not be read, which is when more time is needed. Its menu now opens anyway, without the entries that need Family Link. Saving more time or locking does not start the reader again, so it also works when the reader is broken.
- A disconnect that Windows accepts, but that does not help, is reported after 5 attempts.
- An unlock takes until the next read, so up to 5 minutes by default.

### Step 5.2: the child's app

**Status:** done on 2026-12-28.

**Goal:** the child sees how long the PC can be used, is warned before a foreseeable lock, and is asked to get a parent when the rules cannot be read. Serves must-haves 9, 18 and 21 of the specification.

**Agreed** on 2026-12-28, next to the open points of part 5 below:

- **Every warning is an urgent notification of Windows**, as only those show up during a full-screen program. Rejected: only the last one.
- **Windows asks once in each account** whether the app may send urgent ones. The app sends a first notification when it starts in an account for the first time, so that a parent can be there and allow it, and `--setup` says so. Rejected: setting the permission ourselves, as that is not documented.

**Decisions**

- **Projects:** `src/FamilyLinkWindows.ChildApp` is the WPF program. `src/FamilyLinkWindows.Messages` is a small library for both programs: what the decider tells the app, when to warn, and all texts. It has no windows, so everything in it is tested on Linux too.
- **Where it is installed:** in a folder `child-app` inside the program's own, so that `--install` copies it and the child cannot change it. The build of `FamilyLinkWindows` puts it there.
- **The .NET Desktop Runtime** has to be on the PC. `--install` checks that first, and refuses with a link when it is missing.
- **Starting it:** the decider starts it with the child's own rights, for accounts with locking switched on, as soon as their session is in use. When it ends, it is started again after 2 seconds, and after 5 quick ends in a row only once a minute, with one entry in the event log. It ends together with the decider, so that an update can replace it. By hand, there is no child's app.
- **Locking never depends on it.** Any problem with the app only costs the warnings.
- **Connection:** a named pipe with a random name, which only Windows itself and that account can open. The decider writes, and the app only reads. A way back comes with the PIN in part 8. It carries no ids, and no names of children or devices.
- **Warnings** come 15, 5 and 1 minutes before a lock, with the reason. Whoever signs in with less time left is told at once. When the end moves, they start over. A lock that comes without notice has none.
- **Asking for a parent:** while the rules cannot be read, the app says until when the PC still works, first after 30 minutes and then every hour. A short outage is not worth a notification. With an unlimited grace period, only the window says so.
- **The tray icon** says how long the PC can be used. A click opens a small window with the same, the reason for the next lock, and whether a parent is needed. It has no entry to end the app.
- **Times** are shown in the time zone of the rules, and not in the one of Windows.
- **Muting:** the first time an account is locked, the decider starts the app's program with `--mute` in that session, waits for it for a second at most, and then disconnects. When the child signs in too early, it only disconnects, as fast as before.
- **Changes to a PC:** an entry in the registry of Windows for the name of the notifications, added after each installation or update, and removed by `--uninstall`. The app notes in the child's own profile that the first notification was sent.

- **Times** for the warnings and for asking for a parent are in `settings.json` › `timing`, and the decider sends them to the app (2026-12-28, added while building). Rejected: fixed in the code.
- **Behind the lock screen**, such as after Win+L, the sound is muted too when the lock begins, but not when the session is in the background, as somebody else may be using the PC (2026-12-28, added while building). Rejected: only muting when the desktop is showing.

**Limits**

- The child can switch the notifications off, or refuse the urgent ones.
- Muting covers every sound output that is connected at that moment, for everybody who uses the PC. Headphones that are switched on later are not muted.
- The daily limit is not announced before part 7.

**Tests and documentation**

- Without Windows: when each warning comes, with a late sign-in, an end that moves, and a lock without notice, the reminders, all texts, what the decider sends, when the app is started, started again and slowed down, and that a lock comes first and fast even when the app or muting fails.
- On Windows: the real pipe with its rights, and the window without showing it. No test mutes a PC.
- On GitHub: the app is installed, updated and removed with the program, and its entry in the registry too.
- By hand in the virtual machine, with a prepared script: the first notification, warnings before a bedtime, also in full screen, the window, ending the app, a lock with sound, an outage, an update from step 5.1 while the child is signed in, and uninstalling.
- Updated: the READMEs with one for each new project, `AGENTS.md`, the solution, and the glossary, with **Child's app**: the program in the child's session that shows the time left and warns before a lock.

**Works when**, in the virtual machine, the child is warned 15, 5 and 1 minutes before bedtime, also during a full-screen program, and the sound is off after the lock.

**Open points of part 5**

- [x] Sound while locked (for step 5.2). In the virtual machine, a video plays on after Win+L. After `tsdiscon` it was silent, but that was a remote connection, which behaves differently. On the parent's PC, `tsdiscon` was refused. Decided on 2026-12-28: when locking, the decider starts the program in the child's session for a moment, which mutes every sound output of the PC. The lock waits for it, but for a second at most (changed after the spike, before that it did not wait). Nothing unmutes it, and it is not muted again when somebody uses the volume keys. Rejected: muting through the child's app, as the two would have to work together. It works, see the spike below.
- [x] A lock by a parent: at once, or after a last warning (for step 5.2)? At once, like the phone does (2026-12-28), and so is every lock that could not be foreseen. Rejected: one minute's notice.
- [x] How the child's app is built (for step 5.2): a second program with WPF and its Fluent theme, which the parent's app and the PIN dialog use too (2026-12-28). It needs the .NET Desktop Runtime. Rejected: Windows Forms, as it looks dated, and Avalonia and WinUI 3.
- [x] What a warning looks like (for step 5.2): a normal notification of Windows, which the child can switch off (2026-12-28). Rejected: a window of our own. Whether notifications show up during a full-screen game is tried in a spike.
- [x] Languages (for step 5.2): English, with all texts in one place, so that others can be added (2026-12-28).
- [x] Where the child's app runs (for step 5.2): only for accounts with locking switched on (2026-12-28).
- [x] Spike for step 5.2, in `./.workflow/.temp/spike-child-app/`: does a WPF app that a service starts show a tray icon and notifications in the child's session, do they show up during a full-screen program, and does muting work? Results on 2026-12-28 in the virtual machine, all yes:
  - The app starts in the child's session, shows its icon and its window, and comes back when the child ends it.
  - Without a full-screen program, all kinds of notifications show up. During one, only the kind that Windows calls urgent does. Windows asks whoever sees the first urgent one whether the app may send them.
  - Muting takes about 0.1 seconds. When the session was disconnected at the same moment, it failed, as the sound output of a remote connection was already gone. So muting has to come first.
  - Only tried with the sound of a remote connection, as the virtual machine has no other. On the parent's PC, the state of the real outputs was read correctly, without changing it.
  - A WPF program also builds on Linux, so the checks on Ubuntu can stay.

## Part 6: Parent's app

**Status:** done on 2026-12-31. Chosen after part 8 was dropped.

**Goal:** a parent sees the state of the PC, changes the settings and gives more time without editing files. Serves must-haves 12, 19, 20, 22 and 23 of the specification.

Split into steps, each planned when the one before it is done:

| Step | What                                                                                                        | State |
| ---- | ----------------------------------------------------------------------------------------------------------- | ----- |
| 6.1  | [More time](#step-61-more-time-in---setup), and disabling and enabling the rules, in `--setup`              | Done  |
| 6.2  | [What the child sees](#step-62-what-the-child-sees): the time left first, and another icon                  | Done  |
| 6.3  | [The parent's app](#step-63-the-parents-app): state, more time, settings and the Google sign-in in a window | Done  |

`--setup` comes first, as it is small and can be tried on its own, and the parent's app then only needs a window for what already works.

**Open points of part 6**

- [x] What more time means (for step 6.1): nothing locks until a set time (2026-12-31). Rejected: like bonus time in Family Link, as 30 minutes given shortly before bedtime would end sooner than expected, and one meaning for each restriction, as a parent would have to give time twice when two of them are close.
- [x] Disabling and enabling the rules (for step 6.1): `--setup` has that since step 5.1, as "Switch locking off", and it keeps the account, the child, the device and the used time. But the child's app does not run meanwhile. So the child sees nothing, and all time counts, also when nobody is there. Enabling them again on the same day can then lock at once. Should the child's app go on running meanwhile? No, but the time does not count while the rules are disabled, so that the day goes on where it stopped (2026-12-31). Rejected: counting on, with or without the child's app.
- [x] What that switch is called: enable and disable, and not lock and unlock, as those are what Family Link does, and it would not be clear which one counts (2026-12-31).
- [x] A newer lock in Family Link has to end the time that was given (for step 6.1), see there. Google sends when a lock was made, but `ParentAction.Lock` does not keep it. The form of the saved rules changes with that.

### Step 6.1: more time in `--setup`

**Status:** done on 2026-12-31. Tried in the virtual machine with a real account on 2026-12-31: extra time after a lock, before one, given twice, ended by a lock in Family Link and early, without a connection, and disabling and enabling the rules.

**Goal:** a parent can let a child go on at the PC, before or after it has locked, and can disable all rules for a child and enable them again. Serves must-haves 20 and 23 of the specification.

**Agreed** on 2026-12-31, next to the open points above:

- **Extra time** is its name, to keep it apart from the bonus time of Family Link. It belongs to one Windows account, and is 24 hours at most each time.
- **It ends** at its time, when a parent ends it in `--setup`, or with a newer lock in Family Link.
- **The grace period keeps its own entry**, "Keep the last known rules for longer", as a week without a connection should not lift every bedtime.
- **Enable and disable** are the words for the switch. The setting `lock` becomes `enabled`. Rejected: keeping the old name, or reading both, as there are only test installations.

**Decisions**

- **What it does:** until its end, no restriction locks the account: no bedtime, school time, daily limit, older lock in Family Link or grace period that has ended. After that, all of them apply again, so an older lock then locks at once.
- **Its end:** the amount is added to the next lock, or to now when the PC is locked. The parent sees the time before confirming. Giving more while it runs adds to its end. For the daily limit, the next lock is when the time would be used up without a break.
- **The used time goes on counting** meanwhile, as only the lock is put off.
- **When it is offered:** while the rules are enabled, and the PC is locked or would lock within 24 hours. Otherwise, there is nothing to put off.
- **Where it is kept:** in the assignment in `settings.json`, as `extraTime` with `givenAt` and `until`. The decider notices it within a few seconds, and the reader is not started again, so this works without a connection and with a broken reader.
- **A newer lock in Family Link:** `ParentAction.Lock` gets the time when it was made, which Google sends. A lock that was made after `givenAt` counts, and an older one does not. The form of the saved rules changes, so their version does too.
- **While the rules are disabled:** the time does not count, the child's app does not run, and nothing locks. The event log still says what the other restrictions would do, and only names the daily limit. An account that was just added starts like this.
- **Disabling** happens at once. **Enabling** only asks when it would lock the PC right now, or when the child's app has never run in that account, as it then explains what happens.
- **The menu** begins with what is needed most: for each account, extra time and the switch come first. The switch says "Disable the screen time rules for Child", as "Disable Child" could mean the Windows account.
- **The child's app** says "A parent has given you extra time" and until when, and leaves out the daily limit when nothing of it is left. It warns before the end as before every lock.
- **The event log** says when extra time begins and until when it runs, and when the rules are enabled or disabled.
- **By hand**, there is neither, as nothing is locked.

**Limits**

- Extra time that the child does not use is lost.
- While it runs, changes in Family Link other than a lock do not count, such as an earlier bedtime.
- When a parent locks the device and unlocks it again, what is left of the extra time applies again.
- Settings from an older version are refused because of the new name. The file has to be changed by hand once, or everything set up again.

**Tests and documentation**

- Without Windows: extra time against every restriction, before and after a lock, across midnight and the change to summer time, given twice, ended early, and with an older and a newer lock, an unlock and bonus time. Its end with the daily limit and with breaks. Disabling and enabling during a day, over midnight, and with extra time that still runs. The menu, also without Family Link and with a broken reader. What the child reads, and the warnings before the end. That the event log gets no entry every few seconds. The new form of the rules, and that the old settings are refused with a clear message.
- On GitHub: the installation test with the new setting.
- By hand in the virtual machine, with a prepared script that also renames the setting: extra time before a lock and after one, without a connection, given twice, ended early and by a lock in Family Link, and disabling and enabling again.
- Updated: the READMEs, `AGENTS.md`, and the glossary with **Extra time**: time that a parent gives on the PC, in which nothing locks the account until it ends. **Dry run** then also names disabled rules.

**Works when**, in the virtual machine, a locked account can be used again within seconds after a parent has given extra time, it locks when that ends, and after disabling and enabling the rules, the day goes on with the same used time.

### Step 6.2: what the child sees

**Status:** done on 2026-12-31, as a fast path. Not tried by hand yet, see the tests below.

**Goal:** the child sees at once how much time is left and when the PC locks. Everything else is only there for whoever wants to know. Serves must-have 18 of the specification.

It comes from the try of step 6.1: "until 17:31" and "10 minutes left today" in one window looked like a contradiction, as the second is about the daily limit and not about the extra time.

**Decisions**

- **The window** says "35 minutes left", then "This PC locks at 17:31.", and has "Details", which are closed each time it opens. That a parent is needed stays visible, as the child has to do something then.
- **When no lock comes within a day,** it says until when the PC can be used, or only that it can be used.
- **The details** name why it locks, and how much is left of the daily limit, extra time and bonus time, each only when there is one. Rejected: until when extra time and bonus time run, as two hours next to each other are confusing. While the rules cannot be read, they also say until when the last known ones apply.
- **Notifications keep the reason.** Rejected: leaving it out there too.
- **The icon next to the clock** says "35 minutes left, until 17:31".
- **The parent's icon replaces the clock** in the tray, in the window, for both programs, and later for the parent's app. It is blue, and orange from the first warning on or when a parent is needed. `icon.svg` moves to `assets/`, with the icon files for Windows made from it. `icon.png` is deleted, as 24 pixels are too few.
- **Its origin** is named in the README.
- **Tests:** only automated ones. The parent tries it together with step 6.3.

### Step 6.3: the parent's app

**Status:** done on 2026-12-31. Tried in the virtual machine, together with step 6.2.

**Goal:** a parent sees the state of the PC next to the clock, and does everything there that `--setup` can do, and most of what only `settings.json` could. Serves must-haves 4, 5, 12, 19, 20, 22 and 23 of the specification.

**Agreed** on 2026-12-31:

- **Everything in one step:** "Let's get to a full version quickly and then iterate". Rejected: three steps, for the state and more time, the settings, and the Google sign-in.
- **Windows asks for approval once,** and the window then stays approved until it is closed: "It is already running on an admin desktop - leaving the window open is no worse than having left the desktop unattended". Rejected: asking for each change.
- **The Windows account that installs gets the app.** Others are added or removed in `--setup`. Rejected: every administrator, as a parent with a standard account would not get it.
- **A click on the icon opens a window.** Rejected: only a menu, as it has little room for the state.

**What the parent sees**

- **The icon** is the same as the child's. It is orange when a parent is needed, and blue otherwise. A child's lock that comes soon does not change it. Its text names each account with its time left.
- **The first window** needs no approval. For each account it shows what the child sees, with the details, or that the rules are disabled. It also shows how reading Family Link goes, and what to do when it does not work.
- **Its buttons** carry the shield of Windows. The first one that is used makes Windows ask, and the approved window then takes the place of the first one, at the account that was chosen.
- **The approved window** has three pages:
  - **Children:** for each account the state, extra time (15 or 30 minutes, 1 or 2 hours, or any amount) and ending it, enabling and disabling the rules, which of the four restrictions apply, whom it follows, and removing it. Also adding an account, and keeping the last known rules for longer while they cannot be read.
  - **Settings:** the time zone, both grace periods, when the child is warned, when the count pauses, and which Windows accounts get the parent's app.
  - **Google:** how the sign-in is doing, signing in again or with another account, and the browser.
- **A notification** says that a parent is needed, once when that begins, and once after each sign-in to Windows while it lasts.
- **Only in `settings.json`** stay how often the services work, how often the child is reminded, and how long the reader may take to start.

**Decisions**

- **A new program,** `FamilyLinkWindows.ParentApp`, with WPF like the child's app. It has two modes: next to the clock without rights, and the approved window.
- **The decider starts it** in the session of the parent, sends it the state, and starts it again if it ends, as it does with the child's app. The connection only lets that account read, and nothing is ever read from it. So the app without rights cannot change anything. Rejected: a normal startup entry, as the app would need another way to the state, and would block updates.
- **The approved window works like `--setup`,** on the same files and with the same code. For that, what `--setup` decides moves out of its questions, so that both do and refuse the same.
- **A new library,** `FamilyLinkWindows.Management`, gets the 13 files that both programs need, such as the settings, the decisions and the control of the reader. The program itself cannot be shared, as it puts the parent's app into its folder and each would need the other first. Rejected: compiling the same files into both programs.
- **Each change reads the settings again first,** as the window can be open for hours while `--setup` or another parent changes something.
- **Who is at the PC** is the account of the session, and not the one that approved, as a parent with a standard account types the password of another. This decides who gets the app when installing, and which account the rules cannot be enabled for.
- **The list of parents** is in `settings.json`, as `parents`. It is filled at the first `--install` of this version. An installation without anybody at the screen, such as over SSH, leaves it empty. An account that belongs to a child never gets the app.
- **Before an update,** the decider ends the app and its approved window, as Windows does not replace a folder that is in use.
- **The driver of the browser** is left out of the app's folder, as it has about 130 MB and is not needed there.
- **Must-have 19** says now that Windows asks once for each time the window is opened for changes, not for each change.

**Limits**

- While the decider does not run, there is no icon. `--setup` still works then, and `--status` says why.
- The used time in the approved window can be a minute old, as the decider only saves it that often.
- Anybody at the PC can use an approved window that was left open.
- Installing, updating and removing the program stay on the command line.

**Proven in the virtual machine** on 2026-12-31: Windows asks for approval when an app asks for it that a service has started. The fallback, a normal startup entry, was not needed.

**Added while building it**

- The notification waits for 3 minutes, as a short problem goes away by itself.
- While the rules cannot be read because of the sign-in, the page for the children has a button that leads to it.
- `--check <folder>` draws every window of the app into a picture, with an invented family.

**Order of work,** with one checkpoint at the end: the library, without any change in behaviour. The shared changes for `--setup`. The list of parents and starting the app. The icon and the first window. The approved window. The documentation.

**Tests and documentation**

- Without Windows: every change with what it refuses, also with settings that somebody else has changed meanwhile. The state for the parent, with several accounts, disabled rules and problems. When the notification comes. Who gets the app, and that an account of a child does not. That old settings still work.
- On Windows: that every page can be created, in both themes, and that the connection refuses everybody else, and everything but reading. Pictures of all windows, for the parent to look at before the try by hand.
- On GitHub: the installation test, with the app in its folder, its start, an update while it runs, and uninstalling.
- By hand in the virtual machine, together with step 6.2: installing over the old version, the icon, each page, approval from an administrator and from a standard account with a password, the Google sign-in from the window, and an update while the window is open.
- Updated: the READMEs, `CONTRIBUTE.md` with **Parent's app** in the glossary, and `AGENTS.md`.

**Works when**, in the virtual machine, a parent gives extra time, changes a restriction and signs in to Google again without a terminal, and a locked child can go on within seconds.

## Part 7: Time on the PC and the daily limit

**Status:** done on 2026-12-31. Chosen on 2026-12-28, before part 6. Bonus time already works since part 5. Two of its open points are known open issues now.

Split into two steps, each planned when the one before it is done:

| Step | What                                                                                                     | State |
| ---- | -------------------------------------------------------------------------------------------------------- | ----- |
| 7.1  | [The daily limit](#step-71-the-daily-limit): read it correctly, count the time, warn and lock            | Done  |
| 7.2  | [Pausing the count](#step-72-pausing-the-count) while nobody is at the PC, which the child's app reports | Done  |

Until step 7.2, all time counts while the session is unlocked and in use.

**Agreed** on 2026-12-28:

- **Nobody at the PC:** the child's app reports to the decider when there was no input and nothing plays. Without a report, all time counts, so ending the app gains nothing. A child who writes a program to fake that is not a concern. Rejected: a second program with full rights in the child's session, and no pause at all.
- **The count pauses** after 5 minutes without input, which can be changed in `settings.json`. Those minutes still count.
- **Bonus time is extra**, and works like on the phone: it starts at once and runs by the clock, and the time that was left before is still there afterwards. 30 minutes left and 60 minutes of bonus make 90 minutes.
- **The time on the PC is separate** from the time on the child's other devices, which each get the same limit. One pool for all is an idea for later, see the specification.
- **Used time** survives a restart, and is kept where the child cannot change it.
- **Unlocking** the followed device after the limit of the PC is used up also lifts it on the PC, for the rest of that day.
- **Warnings** come at the same times as before the other locks, and the icon shows how much time is left today.
- **Accounts with locking off** are counted too, and the event log says when the PC would lock. (Replaced in step 6.1: they are not counted.) The child's app does not run there, so nothing pauses the count.

**Open points of part 7**

- [x] Does bonus time run by the clock from the moment it is given, as `FamilyLink.Core` assumes, or only after the normal time is gone, as the parent expected? It starts at once: on the device, a countdown of the bonus time replaced the 10 minutes that were left, and they were back when it had ended (spike, 2026-12-28). Whether it stops while the screen is off was not tried. Google only names when it was given and how long it is.
- [x] Two Windows accounts that follow the same device: one shared limit, or one for each account? Each account gets its own, like each device in Family Link (2026-12-28). A parent can then use one device that nobody plays with, only to set the rules for several siblings. Rejected: a shared limit.
- [x] With one device for several siblings, a lock, an unlock and bonus time also reach all of them. And the pitfall that Google may drop an unused device matters more. Is there a sign of that before the rules can no longer be read? Moved to the known open issues on 2026-12-31.
- [x] `--setup` by hand, in a terminal with administrator rights, may read before the sign-in window is closed, as Edge starts itself again with normal rights then. Seen in the spike on 2026-12-28, where the hidden browser ended with code 21 (the profile is in use). Not checked in the program itself. The installed program opens the window as another user. Moved to the known open issues on 2026-12-31.
- [x] Does Google name a daily limit for today when the weekly ones are off? Yes, and the reader misses it. See the spike below, and step 7.1.
- [x] Spike: how Google sends daily limits. Results on 2026-12-28, with a real account whose weekly limits were off on every day:
  - **A limit for today only** is a change of type 8 in `timeLimit[1][2]`, with `[on, minutes, key]` in `[11]`. Each further change adds another one, and the newest counts. Switching it off adds one with off, and the old minutes.
  - **The device** names it too, twice among its first items, with today's weekday, on, and the time of the change. After switching it off, it is only in `[26]`, as off.
  - **`FamilyLink.Reader` ignored all of that**, as it only looks at a limit of the device when there are weekly ones.
  - **The day of a limit** began at 06:00 for this account, and not at midnight. The reader compares with the calendar day, so it would look at the wrong day between midnight and then.
  - **The app of the parent offers bonus time only when little is left** on the followed device: not with 2 hours left, but with 10 minutes.
- [x] The same spike, on the parent's PC: which signs tell that somebody watches something without touching the PC? Results on 2026-12-28, each over about 20 seconds:
  - **Sound** and the **media controls of Windows** both noticed a video with sound, one while the PC was muted, and music in a minimised window. The media controls also noticed a video that was muted in the player. Neither noticed a paused video or a quiet PC, as it should be.
  - **A video that was muted in full screen** was not noticed by any sign. Why is not known, as a muted one in a window was.
  - **A program that keeps the screen on** and **full screen** are useless: the first was always reported, and the second never.
  - They were read with `IAudioMeterInformation` and `GlobalSystemMediaTransportControlsSessionManager`, in the session of the user and with normal rights.
  - A game was not tried. A controller does not count as input, so only its sound would keep the count going.

### Step 7.1: the daily limit

**Status:** done on 2026-12-30. Tried in the virtual machine with a real account on 2026-12-30: limits for today and weekly ones, warnings, the lock, a restart, a higher limit, bonus time, and an update.

**Found while trying it**

- A limit for today names the weekday with the key of the weekly limit, which newer accounts have in another form than the well-known ones. It is looked up among the weekly limits, which are sent also while they are off.
- Before the day begins at 06:00, Google gives a limit for today to the day that is still running, as the program does.
- Bonus time gets a countdown of its own in the child's app, as "0 minutes left today" was misleading there. The names of times leave out the day only within 18 hours, as "until 01:29" at 01:30 looked like the past.
- On top of the plan: a next day without any time is announced before it begins.

**Goal:** the PC locks when the time of the day is used up, and the child knows how much is left. Serves must-haves 5, 6, 7 and 9 of the specification, except for the pause in 7.

**Decisions**

- **Reading today's limit:** the newest change of type 8 for the followed device counts, when it was made since the day of the limit began. It can set a limit, also when the weekly ones are off, or switch it off. Without such a change, the weekly limit applies. A limit that only the device names, without such a change, is refused as not understood when it contradicts that, instead of being guessed.
- **The day** begins at the hour that Google names, for the limit and for the used time.
- **What counts:** the time in which the session of the account is unlocked and in use, measured by the decider every few seconds with a clock that nobody can set. Several sessions of one account count once. A gap, such as standby, does not count. Bonus time does not count.
- **It also counts without a limit**, as a parent can set one in the middle of the day, and the time before counts then, as on the phone.
- **Where it is kept:** in a file of the decider, `decider.json`, next to the files of the reader in `C:\ProgramData\FamilyLinkWindows\main`, which a child cannot open. It is saved every minute and at each lock, so that a power cut costs a minute at most. An update and a new sign-in keep it, and `--uninstall` always removes it, like everything there. Rejected: the registry, as everything that the program keeps belongs into one place (2026-12-28). The user of the reader could change the file too, but is trusted, see the specification. So the rule in `AGENTS.md` that the decider writes no files there is dropped.
- **The first notification** in an account is noted in that file too, and no longer in the registry of the child: the decider tells the app when to show it. After that, the registry only holds what Windows itself looks up there: the name of the notifications, the source of the event log, and that the user of the reader is hidden.
- **Locking:** as for bedtime, with the reason "the time for today is used up", until the day of the limit ends, or a parent raises today's limit, gives bonus time or unlocks the device.
- **Warnings:** 15, 5 and 1 minutes before, as for the other locks, whichever comes first. The end moves whenever the session is not in use, so a small move does not start the warnings over, and only more time does.
- **The child's app** gets how much time is left today. The icon and the window say that next to the time of the next lock.
- **The event log** names the limit and the used time when the decision changes, and not every move of the end.
- **`--setup`** shows for each account how much of today's limit is used.
- **By hand**, nothing is counted, and the limit is only shown, as before.

**Limits**

- A device that nobody uses never runs out of time, so the app of the parent will probably not offer bonus time for it. Changing today's limit works for it, and does the same.
- Until step 7.2, a PC that is left unlocked uses up the time.

**Tests and documentation**

- Without Windows: every kind of limit for today, with invented answers, before and after the day begins, and answers that are changed or cut off. Counting with sign-ins, a locked screen, two sessions, standby, a restart, bonus time, a limit that is set, raised or lowered during the day, and the change to summer time. When the warnings come when the end moves.
- The file with the used time: missing, damaged, from another version, or not writable, which must not stop the locking.
- On GitHub: the used time survives an update, and is removed by `--uninstall`.
- By hand in the virtual machine, with a prepared script: a limit for today, warnings, the lock, a higher limit, bonus time, a restart, and an early sign-in.
- Updated: the READMEs, `AGENTS.md`, and the glossary with **Used time**: how long an account was in use since the day of the limit began.

**Works when**, in the virtual machine, the PC locks when a limit for today is used up, a restart does not give any time back, and raising the limit in Family Link opens it again.

### Step 7.2: pausing the count

**Status:** done on 2026-12-31. Approved on 2026-12-30.

**Goal:** time in which nobody is at the PC does not use up the daily limit. Serves the pause in must-have 7 of the specification.

**Decisions**

- **When it pauses:** after 5 minutes without any sign of somebody. Those minutes still count. A sign is input with the mouse or keyboard, a sound that is really playing on any output, or a program that Windows lists as playing media. Each sign starts the 5 minutes over, so a short sound now and then keeps the count going.
- **The setting** `pauseAfterMinutes` of `timing` in `settings.json`: 5, or 1 to 1440, or `null` for never.
- **Who decides:** the child's app looks for signs every second, and tells the decider every 5 seconds whether somebody is there. It gets the setting with everything else that the decider tells it.
- **The connection** goes both ways then. The app can only send one of two characters, for "here" and "away". Everything else is ignored, and nothing of it is kept or logged. The name stays random, and other accounts stay kept out.
- **When in doubt, the time counts:** when the last report is older than 15 seconds by a clock that nobody can set, when the app does not run, or when it has just started. So ending the app gains nothing. With several sessions of one account in use, it only pauses when all of them report "away".
- **A sign that Windows cannot read** counts as missing, and the others still count. Otherwise a PC without the media features of Windows would never pause.
- **The child sees nothing special** when coming back, as the time left has simply not gone down. A pause is not logged either.
- Bedtime, a parent's lock and bonus time do not change.

**Limits**

- Music that plays on while nobody is there counts, until it stops or the limit locks the PC. Accepted, as the child can lock the PC. Rejected: a longest time without input, as a long film would be partly free.
- A controller is not a sign, so a game that is played with one and without sound pauses the count. An idea for later, see the specification. Not done now for Xbox controllers either: Windows also reports the smallest movements of their sticks, so one that lies on the desk could keep the count going, which would need a test with a real one.
- A video that is muted in its player, in full screen, was not noticed in the spike. It pauses the count too.
- The sound of another account, which plays on in the background, counts as a sign.
- Accounts with locking off do not have the app, so all of their time counts.

**Not proven yet:** the spike read the signs in a program that the user started. Here, the decider starts it. Notifications and muting work that way, so this probably does too, and the test in the virtual machine shows it. Settled on 2026-12-31: it does, see below.

**Tests and documentation**

- Without Windows: when "away" begins and ends with each kind of sign, a changed and a switched off setting, and a clock that is set. Counting with reports that stop, an app that ends or was just started, and two sessions. That a pause does not repeat a warning.
- On Windows: that the real connection takes both characters and ignores everything else, that only the child's account and the decider have access, and that the real app can read all signs.
- By hand in the virtual machine, with a prepared script that sets 1 minute: nobody there, a video with sound, music in the background, a paused video, and the app ended in the Task Manager.
- Updated: the READMEs, and `AGENTS.md`, which says that nothing may depend on the child's app or trust it. The count is the one exception, which can only give time.

**Works when**, in the virtual machine, the time left stops going down after the PC is left alone, and goes on with input or a video.

**Tried in the virtual machine** on 2026-12-31, with a pause after 1 minute:

- With nobody there, and with a paused video, the count paused about 65 seconds after the last input: the minute, and up to 5 seconds until the next report.
- It went on with a video with sound, with the same video minimised while Windows was muted, and with an alarm sound without any media player.
- It went on for 4.5 minutes without input while a script ended the child's app 9 times. That replaced the Task Manager, where a click is input.
- It also went on with a video that was muted in its player, in a window, while there was no sound at all.
- So all three signs are read correctly in an app that the decider starts. Muting Windows does not hide a sound from the program.
- The automatic tests on Windows only read input and sound in the real app, and not media, as the PCs of GitHub may not have that part of Windows. An error there counts as a missing sign, so a test would not notice it.
- In a first run, the count started again twice, with a script that did not show signs. Input by accident is likely, but not proven. It did not happen again.

## Part 8: Ask a parent

**Status:** dropped on 2026-12-31, before it was planned: "Given that this is only useful before locking, I'm thinking we might just scrap the entire PIN in child app feature." The child's app cannot show anything once the PC is locked, and before that, the phone does the same while the PC is online. More time comes with [part 6](#part-6-parents-app) instead, without a PIN. A button in the child's app that opens the parent's app is an idea for later, see the specification.

**Open points of part 8**

- [x] What more time means: moved to part 6.
- [x] What a parent can do once the PC is locked: more time in `--setup`, and later in the parent's app, see part 6.
- [x] How much a PIN can give at most, what it looks like, what happens after wrong tries, and where it is kept: there is no PIN.
- [x] Whether `--setup` suggests switching locking on: it already asks for that when an account is added, with "no" as the default, since step 5.1.
- [x] What happens to the two open points that part 7 left: they are known open issues now.
- [x] `ParentAction.Lock` does not say when it was made: moved to part 6.

## Part 9: Releases

**Status:** chosen on 2026-12-31: "Let's do the installer first, 'cos I will want the x86-64 .exe and the installer to be Releaes artifacts generated by the release workflow."

**Goal:** somebody downloads one file from GitHub and installs the application without a terminal. Serves must-haves 24 and 25 of the specification.

| Step | What                                                                                                                                  | State   |
| ---- | ------------------------------------------------------------------------------------------------------------------------------------- | ------- |
| 9.1  | [The installer](#step-91-the-installer), which runs `--install`                                                                       | Done    |
| 9.2  | [The release workflow](#step-92-the-release-workflow): a tag runs all tests, and makes a release with the installer and a zip for x64 | Current |

**Agreed** on 2026-12-31: "I like (a) for all questions."

- **.NET:** the installer downloads the Desktop Runtime from Microsoft when it is missing. Rejected: putting it into the installer, which adds 60 MB for everybody, and a program with its own .NET, which gets much bigger and only gets security fixes with a new release.
- **Removing:** the installer adds the entry under "Installed apps", and `--uninstall` in a terminal removes that too. Rejected: an entry made by `--install`, as our own window would have to run while its files are deleted.
- **The program for x64** is a zip with the `.exe` and its folders. Rejected: a single `.exe`, as the apps and the driver of the browser would have to be packed into it, and `--install` changed.
- **Inno Setup** is the official version 7.1.1 from its own releases on GitHub, checked against a fixed checksum, in portable mode, on GitHub and on the parent's PC. Rejected: version 6.7.1 on the machines of GitHub, as every try would need a push, and the unofficial package on NuGet, as what it makes runs with full rights.
- **No signature** at first, so Windows warns about an unknown publisher. The README says so.

### Step 9.1: the installer

**Status:** done on 2026-12-31. Tried in the virtual machine: two updates, removing it with both answers, a missing .NET without and with internet, and "Set it up now".

**What the parent sees**

- **Installing:** a page that says what this is, and that it is unofficial. Then the progress, and a last page that names the icon next to the clock. When the program was not installed before, that page offers "Set it up now", which opens the parent's app at the Google sign-in. Windows asks for approval once, at the start.
- **Updating:** running a newer installer does the same, keeps everything that is set up, and does not offer "Set it up now".
- **When it does not work,** it shows what `--install` has said, and leaves nothing of its own behind.
- **Removing,** under "Installed apps" in Windows: asks whether to delete the settings too, with "no" as the default, and then runs `--uninstall`. It offers to restart Windows when something can only be deleted then.

**Decisions**

- **It only wraps `--install` and `--uninstall`.** It unpacks the program into a temporary folder that only administrators can change, runs it from there, and reads what it says. So there is one way to install, with everything that is tested about it.
- **Its own files** are only the uninstaller, in `Program Files\FamilyLinkWindows Installer`, as `--install` replaces the whole folder of the program.
- **Its name** is `FamilyLinkWindows-<version>-installer.exe`, and not `setup`, which would be confused with `--setup`. **Installer** gets into the glossary.
- **A version number** for all projects, in `Directory.Build.props`, starting with 0.1.0. Windows shows it under "Installed apps".
- **A script** in `installer/` gets Inno Setup, publishes the program and makes the installer. What it downloads and makes is ignored by git.
- **Only 64-bit Windows** on Intel and AMD, from Windows 10 version 2004 on. Windows on ARM is refused, as nobody has tried it.
- **Without windows** (`/VERYSILENT`), it asks nothing, keeps the settings, and tells with the exit code whether it worked. The test uses that.
- **When a parent installs it in the child's session,** with an administrator's password, the child's account gets the parent's app at first. Adding that account as one of a child takes it away again, and then nobody has it. So the window for changes says when nobody gets the app, and leads to where that is chosen. The first page advises to install from the parent's own account.

**Limits**

- The installer needs the internet when .NET is missing.
- An older installer can replace a newer version, as `--install` can. The older one may then refuse the settings.
- English only, like the program.

**Tried before planning,** on the parent's PC: portable mode works without administrator rights and changes nothing in the registry. A small installer unpacked a folder, ran a program from it, and read its output, its errors and its exit code.

**Not proven yet**

- That the uninstaller can remove everything while `--uninstall` runs from the installed folder, and that `--uninstall` in a terminal can remove the entry of the installer. The test on GitHub and the virtual machine show it.

**Order of work,** with one checkpoint at the end: the version number. The script and the installer. Removing, both ways. "Set it up now", and the hint when nobody gets the app. The test on GitHub. The documentation.

**Tests and documentation**

- Without Windows: when the window for changes says that nobody gets the app, and that the program and the installer use the same names.
- On GitHub: a real installation without windows, with the services, the entry and its version, then an update, removing it, and `--uninstall` in a terminal after another installation. It runs next to the existing installation test, one after the other.
- By hand in the virtual machine: the pages, .NET when it is missing, "Set it up now", an update over the version that is there, removing with both answers, and a failure.
- Updated: `README.md` with installing and removing, the README of the program, a new one in `installer/`, `CONTRIBUTE.md` with the glossary, `AGENTS.md`, and the CI workflow.

**Works when**, in the virtual machine without .NET, a parent gets from the downloaded file to the Google sign-in without a terminal, and later removes everything under "Installed apps".

### Step 9.2: the release workflow

**Status:** built on 2026-12-31. The workflow has made a draft of `v0.1.0`, which stays hidden. The first public version comes after part 10.

**How a release is made**

1. A commit on `develop` sets the version in `Directory.Build.props`, and adds a section for it to `CHANGELOG.md`.
2. `master` moves to that commit, and the tag `v<version>` is set there and pushed.
3. GitHub checks that the tag, the version and the section agree. It runs all tests on both systems, and makes a draft of the release with both files and the text.
4. The parent tries the installer of the draft in the virtual machine, and publishes it on GitHub.

**Agreed** on 2026-12-31: "(a) for all"

- **A draft first,** which only somebody who can write to the repository sees. Rejected: publishing at once, as the first person to try the file would be a stranger.
- **From `master`, also before 1.0,** and marked as a pre-release then. Changed on 2026-12-31, before the first release: "Can ee merge to master, push and do a v0.1.0 prerelease from master?" and "Every release". Visitors of the project see `master`, so they get the README of the latest release. Dropped with that: releases from `develop` until 1.0, and showing `develop` on GitHub.
- **A fixed commit of `DotNetSelfManagedService`,** for tests and releases. Rejected: its newest one, as the same tag could give different results later.
- **Published releases are immutable,** a setting that the parent has switched on. The files and the tag of a published version can never be changed, which matters as nothing is signed.
- **`CHANGELOG.md`,** with a short section for each version, written for parents. Rejected: the list that GitHub makes, as that comes from pull requests.

**Decisions**

- **The tests are not written down twice.** `release.yml` calls `ci.yml`, which uses the same commit then. The fixed commit of the library is only there too. For a tag, `ci.yml` also keeps the installer and the zip for the release, so the installer that is released is the file that the tests have installed.
- **The zip** is made by `installer/build.ps1` from the same folder as the installer, as `FamilyLinkWindows-<version>-win-x64.zip`.
- **Only the last job may write** to the repository, with the token that GitHub gives to each run. There are no secrets.
- **The text of a release** is its section of the changelog, and then which file is for whom, how to get past the warning about the unknown publisher, and that the zip needs .NET. A script makes it, so that it can be tried without a release.
- **Licences:** the program brings its own licence, and a list of the parts from others with theirs. All packages are MIT, except for two files of the Windows SDK in the apps, which Microsoft allows passing on as a part of a program. Playwright and Node.js have their own files with them already. A test compares the list with the packages, so that a new one cannot be forgotten.
- **When something fails,** there is no release. As long as nothing is published, the same version can be tagged again. A published version never changes.

**Limits**

- Windows warns about the unknown publisher, and may also do so when the file is downloaded.
- The fixed commit is changed by hand, as Dependabot does not see it. Whoever builds on their own PC uses what is checked out there.

**Not proven yet**

- The workflow itself, as only a tag starts it. The first draft shows it, and nobody else sees that.
- What Edge and Windows say about the downloaded file. So far, it was only copied into the virtual machine.

**Order of work:** the licences. The zip. The fixed commit, and `ci.yml` for both uses. The release workflow with its text. The changelog and the documentation. Then a checkpoint with a commit and a push. After that, each with its own yes: moving `master` with the tag `v0.1.0`, and publishing the draft.

**Tests and documentation**

- Everywhere: the changelog has a section for the version, and the list of licences has every package.
- On GitHub: the program from the unpacked zip answers `--status`.
- On this PC: the text of the release, for a right and a wrong tag.
- By hand in the virtual machine: the installer from the draft. After publishing, the same as a download in Edge, to see the warnings.
- Updated: `README.md` with where to download it and the warnings, `CONTRIBUTE.md` with how to make a release, `installer/README.md`, and `AGENTS.md`.

**Works when** somebody opens the page of the project on GitHub, finds the installer, and gets it running in the virtual machine with nothing but the README.

## Part 10: Rules on the PC

**Status:** chosen on 2027-01-01: "I see the application we've build being completely usable without FamilyLink, so if a user doesn't want remove control/monitofing via FamilyLink, why not allow still using the allication directly".

**Goal:** a parent sets bedtime, school time, the daily limit and locks on the PC, without a Google account. With a sign-in and a followed device, each of them can come from Family Link instead. Serves must-haves 2, 4, 5, 6, 8, 12, 21, 23, 26 and 27 of the specification.

| Step | What                                                                                                        | State |
| ---- | ----------------------------------------------------------------------------------------------------------- | ----- |
| 10.1 | [The rules and `--setup`](#step-101-the-rules-and---setup): where each rule comes from, and locking now     | Built |
| 10.2 | [The week in the parent's app](#step-102-the-week-in-the-parents-app), and adding an account without Google | Next  |

The first public version comes after this part. It is a new version, as `v0.1.0` stays a hidden draft.

**Agreed** on 2027-01-01: "Agreed with all recommendations, proceed"

- **One bedtime and one school time for each weekday,** as in Family Link. Rejected: several a day.
- **A new day begins at 06:00** for a daily limit that is set on the PC, and a parent can change that. Rejected: midnight, as a child who is still up would get a new limit then.
- **Back from Family Link to the PC,** the hours of Family Link are the start. When other hours were entered on the PC before, the application asks which ones to keep. Rejected: always those of Family Link, as what a parent has typed would be gone without a word.
- **One button ends the use of Family Link:** it deletes the Google sign-in, and every rule moves to the PC with its last hours. Rejected: moving each rule by hand first.
- **A week is one line in `--setup`,** such as `mon-fri 21:00-07:00, sat-sun 22:30-08:00`. Rejected: seven questions.
- **One try in the virtual machine,** after both steps. Rejected: one after each, as everything would have to be set up twice.

### Step 10.1: the rules and `--setup`

**Status:** approved and built on 2027-01-01. The try in the virtual machine follows after step 10.2, for both.

**Goal:** the decider applies rules that come from the PC, from Family Link, or partly from both, and `--setup` can change everything about them.

**Decisions**

- **The settings:** in an assignment, `follows` holds the child and the device, and can be empty. `bedtime`, `schoolTime` and `dailyLimit` each have a `source` (`off`, `pc` or `familyLink`) and the values of the PC, which stay when the source changes. `familyLinkActions` says whether the locks, unlocks and bonus time of Family Link count. `parentAction` is the last lock or unlock on the PC. For the whole PC, there are `useFamilyLink` and `dayBegins`. These take the place of `enforce`, `child` and `followedDevice`. Rejected: keeping the switches of `enforce` next to a source, as two settings could then contradict each other.
- **A new account** has the PC as the source of everything, and no hours, so nothing is restricted.
- **Putting the rules together** happens in one place, which makes one `ScreenTimeRules` out of the sources. The policy, locking, the used time, extra time and the child's app stay as they are. The hour at which the day begins comes from where the daily limit comes from.
- **Locks and unlocks** on the PC are the same as those of Family Link: a lock lasts until it is lifted, and an unlock lifts what restricts at that moment. The newest one counts, wherever it was made. An unlock does not help once a grace period has ended, which has its own entry. Both are only offered while the rules are enabled.
- **Only an account that takes something from Family Link** has a grace period, and a problem with reading only matters there. Before Family Link was read for the first time, what is set on the PC applies already, and the parent sees that the rest is missing.
- **The reader rests** until a parent has signed in, which sets `useFamilyLink`. It then starts no browser and reports no problem. It still gets installed together with its hidden user, see "Later" in the specification.
- **Choosing a device** for an account that takes nothing from Family Link asks whether to use everything from there, and names bedtime, school time, the daily limit, and locks with bonus time. A no changes nothing else. Another device later keeps the sources.
- **Ending it** is also possible for one account alone. Its rules then move to the PC in the same way, and the sign-in stays.
- **A rule that was off in Family Link** becomes off on the PC, with its hours.
- **The week in words** is read and written in one place, for `--setup` and for messages: days or ranges of days, `daily`, and then hours or an amount of time. Days that are not named have none. A day that is named twice, the same start and end, and anything unknown is refused with what is wrong.
- **`--setup`** begins without Google: the time zone, and then the Windows account of the child. The main menu lists the accounts, and each has a menu of its own: extra time, locking and unlocking, enabling and disabling, the three rules with their sources, Family Link, and removing it. Everything else of the parent's app is there too: the grace periods, the warnings, when the count pauses, when a day begins, who gets the parent's app, and the browser.
- **By hand,** without an installation, the rules on the PC work too, and are only shown, as before.
- **Old settings are not converted,** as nothing is public yet. They are refused with a message that names what to do.
- **In between,** the parent's app only loses its four boxes for the restrictions, which step 10.2 replaces.
- **No new packages.**

**Decided while building**

- **A week is kept in `settings.json` in the same words** that a parent types, such as `"onPc": "mon-fri 21:00-07:00"`. Rejected: a list with seven entries, which nobody can change by hand.
- **Choosing "on this PC" for a rule switches it on,** also when it was off in Family Link, as the parent has chosen it just then. Only ending to follow a device keeps it off.
- **A lock that counts stays** when an account stops following a device, and so does an unlock or bonus time that runs. Otherwise, ending the use of Family Link would unlock the PC.
- **Ending the use of Family Link** deletes the sign-ins of both browsers, and whatever is known about the family.
- **A change that would lock the account right now** asks first, as enabling the rules does already.
- **Without a connection or a browser,** `--setup` goes on. It ended before, except when somebody was set up already.
- **A problem with reading** is still shown when an account follows a device but takes nothing from there. It just calls nobody.

**Limits**

- "The newest counts" compares the clock of the PC with the one of Google, as extra time does already. A standard account cannot change the clock of Windows.
- As in Family Link, an unlock also ends bonus time that is still running.

**Order of work:** the sources and how they are put together. The decider and the reader. The changes that both programs share. `--setup`. The documentation. Then a checkpoint with a commit.

**Tests and documentation**

- Without Windows: every combination of sources, also with a day that begins at another hour. A lock and an unlock on the PC against newer and older ones of Family Link, extra time and bonus time. That accounts without Family Link never have a grace period, also when the reader is silent. Moving rules to the PC, with and without other hours. That the reader starts no browser before a sign-in. The words for a week, in both directions, with everything that is refused. Each menu of `--setup`, and that it can change all that the parent's app can. That old settings are refused with a clear message.
- On GitHub: the installation test sets up an account without Google, and locks it with a rule of the PC.
- Updated: the READMEs, `CONTRIBUTE.md`, and `AGENTS.md`.

**Works when** the installation test on GitHub locks an account at a bedtime that is set on the PC, without any browser.

### Step 10.2: the week in the parent's app

**Status:** approved on 2027-01-01.

**Goal:** a parent does everything of step 10.1 in the window, without reading a manual and without a Google account. Serves must-haves 4, 5, 19, 26 and 27 of the specification.

**Agreed** on 2027-01-01: "I approve of all recomendations"

- **Each rule is one line in the card of the account,** such as "Bedtime: mon-fri 21:00-07:00, on this PC", and opens when it is clicked. Rejected: all tables always open, as two children would have six of them, and a page for each child, as it is one more level.
- **"Save" and "Cancel" for each rule.** Rejected: saving each field at once, as a week that is only half changed could lock the child.
- **A time is chosen from a list in steps of half an hour, or typed.** Rejected: only typing, as one has to know the form, and only the list, as 20:45 would be impossible.
- **Copying a day** offers "Monday to Friday", "Saturday and Sunday" and "Every day". Rejected: always every day, as the weekend usually differs.
- **A note in the card** says that the rules are set but disabled, with the button that enables them. Rejected: a question after saving, as it comes before the other rules are set, and nothing new, as a parent could believe that the bedtime works.

**The card of an account**

- **The three rules** each have the choice "Off", "On this PC" or "From Family Link". The last one is only there when the account follows a device. Below it is a table with one row for each weekday: a checkbox, from and until, or the amount of time for the daily limit, and the button that copies the day.
- **A day without its checkbox** has no bedtime, school time or limit. A limit of 0 minutes is possible, and means no time at all.
- **"Off"** keeps the hours, and shows them without letting anybody change them. So does "From Family Link", with the hours from there, or with a text that they are off there or were not read yet.
- **From Family Link to the PC,** the table begins with what Family Link said last. When other hours were entered on the PC before, a question asks which ones to keep, with both in words.
- **Saving** checks the week first and names the day on which something is wrong. When it would lock the child right now, it asks once. Nothing is saved without a yes.
- **What is not saved yet stays** while the page refreshes itself, and when something else is changed. When `--setup` or another parent has changed the same rule meanwhile, the one that is saved last counts. Everything else of them stays.
- **"Lock now" and "Unlock"** are next to extra time, without a question, as each undoes the other. Only what helps is offered, and only while the rules are enabled. Nobody can lock the account that they are using themselves.
- **Family Link** has its own fold: the child and the device, whether locks, unlocks and bonus time from there count, and the end of following it. It is not there while Family Link is not used. Removing the account moves out of it, to the end of the card.

**Everything else**

- **Adding an account** needs the Windows account, and the time zone the first time. Its card then opens with nothing set. Following a device comes afterwards, in the card.
- **The page "Google" becomes "Family Link".** Before a sign-in, it says what signing in is good for and that nothing is missing without it. Afterwards, it says how reading goes, and has the browser, another sign-in, and the button that ends its use. That one says first what happens, and asks for each rule with other hours, as `--setup` does.
- **After the first sign-in,** the page leads to the accounts, as signing in alone changes no rule.
- **The page "Settings"** gets the hour at which a day begins. What is only about reading Family Link is hidden while it is not used.
- **The first window** no longer asks for a sign-in when no account is set up, and has no line about reading while Family Link is not used.
- **What the window decides** goes into `ParentControl`, and is tested there without Windows. That includes the table of a week as plain data: reading it, checking it, and copying a day. `--setup` keeps its own questions, and both use `RuleChanges`.
- **No new packages,** and nothing changes in the settings, the decider or the reader.

**Limits**

- One bedtime and one school time for each weekday, as agreed for part 10.
- Hours are written with 24 hours, as everywhere in the program.

**Order of work,** with one checkpoint at the end: what the window decides, with its tests. The rules in the card. Locking, Family Link and adding in the card. The other pages and the first window. The pictures. The documentation.

**Tests and documentation**

- Without Windows: every change with what it refuses, as in step 6.3, also with settings that somebody else has changed meanwhile. A week to a table and back, also with hours from Family Link that fit no step of the list. Copying a day. When saving asks. Locking and unlocking, and that one's own account is refused. Adding without Google. Ending Family Link for one account and for all. That no text mentions Family Link where it is not used.
- On Windows: that every page can be created in both themes, with a family without Family Link, one with everything from there, and one with both. Pictures of all of them, for the parent to look at before the try by hand.
- By hand in the virtual machine, for both steps: a new installation without Google, each rule with its lock, locking and unlocking, `--setup`, then signing in, following a device with everything and with single rules, being offline, and ending the use of Family Link.
- Updated: the READMEs, with a description for parents who do not use Family Link, and `AGENTS.md` where it names the page or the window.

**Works when**, in the virtual machine, a parent installs the program and sets a bedtime without a Google account, and the PC locks at that time.

## Known open issues

- **The other accounts for the browser** (step 4.5), deferred on 2026-12-28: "Let's skip and plan on dropping 4.5, but don't completely forget about it yet - I might want to come back to it". The user that the application creates works well, is hidden, and is cleaned up. An existing account would no longer keep the Google sign-in apart from what else that account does. Before it is dropped for good, ask the parent. When it is picked up:
  - The account that runs the browser is chosen when installing: a new limited user (the default), an existing account, or the parent's own (`self`). An account that does not exist, or a wrong password, makes the installation fail, and never leads to a new user silently. The account's name is shown before its password is asked for, in a window. Only a user that this application created is ever deleted.
  - Does the hidden browser work in a service that runs as an administrator? Only tested with a limited user. Needs a spike before `self` is offered.
  - The parent's app (part 6) will do the Google sign-in for the created user only. Picking this up after part 6 means changing that sign-in again.
- **A followed device that nobody uses** (from part 7), deferred on 2026-12-31, as it needs weeks of watching: Google may drop such a device, for example one that only sets the rules for several siblings. Is there a sign of that before the rules can no longer be read?
- **`--setup` by hand may read before the sign-in window is closed** (from part 7), deferred on 2026-12-31, as it does not concern the installed program: in a terminal with administrator rights, Edge starts itself again with normal rights. The hidden browser ended with code 21 in the spike on 2026-12-28. Not checked in the program itself.
