# Specification

**Status:** approved on 2026-12-25. Must-have 3 revised and approved on 2026-12-26. Must-have 17 revised and approved on 2026-12-27. Must-have 17 revised again and approved on 2026-12-27. Must-have 21 revised and approved on 2026-12-27. Must-haves 9 and 22 revised and approved on 2026-12-28. Must-have 3 revised again and approved on 2026-12-28. Must-haves 19, 20 and 22 revised, and 23 added, and approved on 2026-12-31. Must-have 10 revised and approved on 2026-12-31. Must-haves 24 and 25 added and approved on 2026-12-31. The idea and must-haves 2, 4, 5, 6, 8, 12, 21 and 23 revised, and 26 and 27 added, and approved on 2027-01-01.

## Idea

A Windows application that limits a child's screen time on a PC, with the kinds of rules that Google Family Link has: bedtime, school time, a daily limit, locks, and more time. A parent sets them on the PC, or takes them from Family Link. As Family Link does not support Windows, the PC then follows one of the child's existing Family Link devices. Without Family Link, the application is complete, and every change is made at the PC. With it, a parent can also manage the rules from a phone.

## Must have

1. **No server.** Everything runs on the child's PC.
2. **Reads Family Link through a signed-in browser,** once a parent uses it. A dedicated browser profile holds the parent's Google session. Requests run inside the Family Link page. The script there reads one Google cookie to sign each request, and no cookie or token ever leaves the page, or is stored or logged by the application.
3. **The session is kept away from the child.** The profile belongs to a limited Windows account that setup creates for it, and that the child's account cannot read.
4. **Family Link is optional.** Everything works without a Google sign-in. A parent can sign in at any time, choose the child and the device to follow for each Windows account, and change or end that later.
5. **One source for each rule.** For each Windows account, bedtime, school time and the daily limit can each be off, set on the PC for every weekday, or come from Family Link. At first they are set on the PC, and nothing is restricted until a parent enters something. A parent's locks, unlocks and bonus time in Family Link count or do not count, with a switch of their own. When a parent has chosen a device to follow, the application asks whether to use everything from Family Link, says what that includes, such as school time, and changes nothing without a yes. Each rule can be switched on its own at any time. One that is switched back to the PC starts with what Family Link said last. If other hours were entered on the PC before, the application asks which ones to keep.
6. **Follows today's changes.** For what comes from Family Link, changes for today only, unlocks and bonus time count, not only the weekly schedule.
7. **Counts its own time.** The daily limit applies to time spent on the PC, as Family Link gives each device its own daily limit. Time counts while the child's session is unlocked and in use. It pauses after a few minutes without input, unless video or sound is playing.
8. **Works offline.** What is set on the PC always applies. What comes from Family Link applies from the last known rules, for a limited time: see must-have 21.
9. **Locks the Windows session when access ends**, and locks it again if the child signs back in before access returns. Programs stay open. The PC's sound is muted when it locks. The child is warned beforehand, except when a lock comes without notice, such as a parent's lock.
10. **Dry run.** The application can report what it would do without locking anything. A new installation starts this way. Time on the PC is not counted then, so the daily limit is only named.
11. **Honest setup.** Setup asks the parent to confirm that an administrator account for the parent exists and that the child's account is a standard one, and to pick the child's Windows account. It warns, but does not stop, when the disk is not encrypted.
12. **Tells the parent when it needs attention**, above all when a Google sign-in that it uses has expired, in the parent's app.
13. **Read-only.** This version changes nothing in Family Link.
14. **One program, service or command line.** It detects how it was started. As a service, it does its work. From the command line it does the same work, unless given one of `--install`, `--uninstall`, `--start`, `--stop`, `--restart` or `--status`.
15. **Safe on the command line.** Run by hand, it is a dry run by default, and it never runs alongside the service. It uses its own settings and Google sign-in, as it runs under another account.
16. **Installs itself completely.** `--install` asks for administrator approval, copies everything to `Program Files`, so that the child cannot replace the files, and sets up the service, the child's app and the parent's app. Failures are always shown.
17. **Uninstalls cleanly.** `--uninstall` always deletes the Google sign-in and the Windows user that this application created. It asks whether to delete the settings too, unless `--purge` already says so. When it cannot ask, it keeps them, and says where they are and that `--uninstall --purge` deletes them.
18. **Child's app.** Sits in the tray of the child's session, shows warnings and notices whether the PC is in use. The service starts it at sign-in, and again if it is ended.
19. **Parent's app.** Starts with the parent's Windows account and sits in the tray. It shows the state without administrator rights. To change something, Windows asks for approval once, and the window then stays approved until it is closed (2026-12-31). This works from an administrator account, and from a standard one with an administrator's password. Giving more time, and disabling and enabling the rules, are part of it: see must-haves 20, 22 and 23.
20. **More time from a parent.** A parent can give a child's Windows account more time, with an end, in `--setup` or in the parent's app. This works before and after the PC has locked, for every restriction, and without a connection. Like every other change, it needs the approval of a Windows administrator.
21. **Old rules end in a lock.** This is about every Windows account that takes something from Family Link, even if other rules are set on the PC. When the rules can no longer be read, a grace period starts with the first failed read. The last known rules keep applying, and the child's app keeps asking the child to get a parent. When it ends, the PC locks until the rules can be read again or a parent extends it. Restarting the PC neither resets nor pauses it. The program only gets a moment after each start, 2 minutes by default, to read the rules before a grace period that has ended locks the PC. There are two settings, both 24 hours by default, and each can be longer or unlimited:
    - **offline:** Family Link cannot be reached;
    - **needs a parent:** the sign-in has expired, or Family Link answers but the rules cannot be read.
22. **Extending the grace period.** A parent can extend it by as much time as they choose, in minutes or hours, as often as needed, in `--setup` or in the parent's app.
23. **Disabling and enabling the rules.** A parent can disable the screen time rules for one Windows account, and enable them again, with one choice in `--setup` or in the parent's app. While they are disabled, nothing locks that account, not even a parent's lock, on the PC or in Family Link. The account stays set up, and nothing has to be entered again. It is called disabling and enabling, as locking and unlocking is what Family Link does.
24. **Installer.** A program with windows installs, updates and removes the application without a terminal. It does the same as `--install` and `--uninstall`, and gets what is missing on the PC, such as .NET. Windows lists the application under "Installed apps".
25. **Releases on GitHub.** Each release has the installer, and the program for 64-bit Windows as a zip. GitHub makes both from the released source, and only when all tests pass.
26. **Locking now.** A parent can lock a child's Windows account at once, and unlock it again, in `--setup` or in the parent's app. Both mean the same as in Family Link: a lock lasts until it is lifted, and an unlock lifts what restricts the account at that moment, but not what begins later. Whatever a parent did last counts, on the PC or in Family Link.
27. **The same in the terminal.** Whatever a parent can change in the parent's app can also be changed in `--setup`.

## Size

Built for one family's own PCs first, with an installer, a settings screen and the command line. It may be public, without a promise of support, and can grow later.

## Later

- **Shared app time.** One pool for an app such as YouTube across the PC and the child's other devices, by lowering the app's limit in Family Link as PC time is used. Optional, and the first feature to change anything in Family Link.
- **One pool of screen time** for the PC and the child's other devices, instead of the same limit for each. To be discussed once shared app time exists.
- **Limits for apps and websites on the PC.** To be planned after must-haves 4 and 5. A prerequisite for shared app time. Agreed on 2027-01-01:
  - **An app** is a name with everything that belongs to it on the PC: programs, installed web apps and websites. A parent can see, add and change them, in the parent's app and in `--setup`. Well-known ones, and those with the same or a similar name as an app in Family Link, are suggested.
  - **A group** is a name with several apps, such as "Games". An app can be in several groups.
  - **Each app and each group** can be blocked, have a daily limit set on the PC, or follow an app in Family Link. The apps of a group share its time.
  - **Several limits for one app** all count, and the first one that is reached applies. Such an app is marked with a "*", so that a parent notices it.
- **A report of app use on the PC**, kept by this application.
- **Game controllers as a sign that somebody is there,** so that a game without sound does not pause the count of the time. Starting with Xbox controllers, which are easy to read, but also report the smallest movements while they lie on the desk.
- **An "Ask a parent" button in the child's app**, which opens the parent's app. Windows then asks for an administrator's password on its own protected screen. Only if switching to the parent's account turns out to be annoying, as that password opens far more than more time.
- **Choosing another account for the browser**, such as an existing one or the parent's own. See the known open issues in `PLAN.md`.
- **Changes for one day on the PC,** such as a later bedtime today. Extra time and locking now cover most of it.
- **No trace of Family Link where it is not used.** At first, the service that reads it and its hidden Windows user are always installed, and do nothing until an account follows a device.

## Will not do

- Report PC usage to Google, or pose as a Chromebook or another Google client.
- Protect against someone with administrator rights on the PC, or against a child who writes programs or starts another system to get around the limits.

## Pitfalls

- **Private API.** Google can change or block it without notice, and using it may breach its terms of service. Everything that comes from Family Link depends on it.
- **Unknown life of the sign-in.** How long an unattended session lasts is being tested. If it is short, the parent has to sign in often, and the PC locks when they do not. Taken by part 1 of the plan: a night and restarts are fine, weeks are not tested yet.
- **The sign-in is tied to the browser and the PC.** Since version 146, Chrome and Edge on Windows can bind a Google session to the computer, and only that browser can renew its short-lived cookies. Another project saw copied sessions end after about two hours. So the parent has to sign in within the profile that the service uses, and that same browser has to keep the session alive. Whether this works from a service under its own account belongs to the first spike. Taken by part 1 of the plan, and resolved there: it works.
- **A lock after the grace period cannot be lifted from the phone.** An unlock in Family Link does not reach a PC that cannot read it. A parent has to renew the sign-in or extend the grace period at the PC, or the PC has to be back online.
- **A change by Google can lock every PC.** If the rules can no longer be read, signing in again does not help. Until the application is updated, the parent has to keep extending the grace period, or set it to unlimited. Or the parent switches the rules to the PC, where they start with the last known ones.
- **Browser in a background service.** Reading with an invisible browser works in a normal user session. It has not been tried from a Windows service under a separate account. Taken by part 1 of the plan, and resolved there: it works.
- **Schedules look active when they are off.** Google lists a device's bedtime and school time as on even after they are switched off. Only a change for today, or else the weekly switch, decides.
- **The child's app can be ended.** It runs as the child, who can end it. The service has to notice that, and must be able to lock the session without it. Taken by part 2 of the plan.
- **The PIN can be seen.** It is typed in the child's session, where a determined child could record it or fake the dialog. So it only grants extra time, never access to settings, and should not be a PIN used elsewhere. Resolved on 2026-12-31: there is no PIN.
- **Starting an app in the child's session needs high privileges**, and so may locking it. A browser should not run with those, so the two have to be kept apart. Taken by part 2 of the plan.
- **Late usage data.** Settings arrive within seconds, but app usage was seen 20 to 41 minutes late, and the device's own total stood still for over 40 minutes. This limits how exact shared app time can be.
- **The followed device can disappear.** If the PC follows an unused device, Google may drop it, or a parent may remove it.
- **Unverified rules.** An active daily limit follows other projects' findings and has not been checked against a real account. Bonus time was, on 2026-12-27.
- **The time zone moves the rules.** Family Link only sends hours, and Windows normally lets standard users change the time zone. A child could move bedtime that way. Taken by part 4 of the plan.
- **Settings of an older version.** The settings refuse every name that they do not know. So after an update that changes names, they cannot be used, and nothing is restricted. Until the first release, setting up again is enough. After it, every version has to convert the settings of the ones before.

## Decisions

- **When access ends:** the Windows lock screen. Rejected: a full-screen message, which is easy to get around, and signing out, which loses unsaved work.
- **Rules that cannot be read:** a grace period, then a lock, whether the PC is offline, the sign-in has expired or Google changed something. Rejected: keeping the last known rules for good, as a child could stay quiet after a holiday, or stay offline, and keep the holiday rules; and allowing everything, which rewards unplugging the network. Accepted consequence: a long outage or trip locks the PC unless a parent extends the grace period.
- **Time on the PC:** unlocked and in use.
- **Audience:** my family first.
- **Warnings:** the child is warned 15, 5 and 1 minutes before access ends.
- **Parent override:** possible at any time, not only when Family Link cannot be reached, and always with an end time. A newer lock from Family Link cancels it. The one exception is disabling the rules, which lasts until a parent enables them again (2026-12-31).
- **No PIN:** a parent always uses the administrator prompt of Windows (2026-12-31). Rejected: a PIN in the child's app, as it only helps before the PC locks, the phone already does the same while the PC is online, and it would have to be stored, protected against guessing, and sent from the child's session to a service with full rights.
- **Once locked:** more time comes from Family Link, or from `--setup` or the parent's app in the parent's own Windows account, as the child's app cannot show anything on the Windows lock screen.
- **Starting the child's app:** by the service. Rejected: a normal startup entry, which the child can probably switch off.
- **Service library:** running as a service or from the command line, and managing the service, go into a separate, reusable repository, `DotNetSelfManagedService`. Rejected: a project in this repository.
- **Several children:** each child's Windows account has rules of its own, and can follow its own child and device. Accounts that are not set up are never restricted.
- **Trust:** the Windows user that reads Family Link is trusted, as only an administrator can get at it. Rejected: protecting the rest of the program from it.
- **Parent's app:** starts with the Windows account that ran the install, unless another is chosen.
- **Family Link is optional** (2027-01-01), and each rule has one source, so that there are never two versions of it. Rejected: that the rules set on the PC take over after the grace period, as a child could unplug the network to get rid of those from Family Link; that only one side can lock or give more time; and deciding for the parent where the rules come from once a device is chosen.
- **Name:** it stays FamilyLinkWindows, as the application is either a client of Family Link for Windows, or has its features (2027-01-01). Rejected: a name without Family Link.
- **First public version:** the one in which Family Link is optional (2027-01-01). The draft of `v0.1.0` stays hidden, and only serves to try the installer. Rejected: publishing it now, as the next version would have to convert its settings.

## Notes for the plan

Agreed while discussing the specification. `PLAN.md` builds on them, and applies where the two differ.

- **First, a spike:** can a Windows service under a limited account run the hidden browser with the parent's sign-in, and how does the parent sign in to that account's browser profile? It needs a test service on a PC, so it is asked for separately.
- **Order of work:**
  1. Read Family Link, and lock for the parent's locks, downtime and school time.
  2. Count the time spent on the PC, and apply the daily limit and bonus time.
  3. Ask a parent.
  4. Later: app limits, app use and shared app time.
- **Two services from one program:** a small privileged one that decides, locks and starts the child's app, and a limited one that runs the browser.
- **Projects:** the rules (`FamilyLink.Core`, exists as a draft), the Family Link reader, the service, the child's app, the parent's app, and the messages between the service and the apps.
- **`DotNetSelfManagedService`** (`../DotNetSelfManagedService`):
  - In: detecting service or command line, the flags of must-have 14, administrator approval, copying to `Program Files`, preventing two running copies, and several services in one program.
  - Out: starting the child's app, the parent's startup entry, and anything about Family Link.
  - Windows only for now. The public API names nothing specific to Windows, except options openly marked as such. The Windows code sits behind one internal interface, and the library targets plain `net10.0` and reports other systems as unsupported.
  - Used through its relative path at first, and as a NuGet package before CI has to pass here.
  - Its CI can install, start, stop and uninstall a real service.

## Open points

- [x] How a parent who rarely signs in to the child's PC learns that something needs attention: see must-have 21.
- [x] Length of the grace period, and extending it: see must-haves 21 and 22.
- [x] Staying offline, or rules that cannot be read: see must-have 21.
- [x] Which Windows account the parent's app starts with: see Decisions.
