# FamilyLinkWindows

The program. It has two services: the **reader** reads Family Link with few rights, and the **decider** decides from that what the PC does, with full rights. It locks the Windows accounts for which a parent has enabled the screen time rules, and only reports what it would do for all others (a dry run). By hand, both run in one window and work in the same way, but nothing is ever locked. It is built on [`DotNetSelfManagedService`](https://github.com/ofzza/DotNetSelfManagedService), which describes the other flags.

```powershell
FamilyLinkWindows.exe --setup              # sign in to Google, and choose which child and device the PC follows
FamilyLinkWindows.exe                      # run both services in this window, and show what would happen
FamilyLinkWindows.exe --install            # install both services, or update them
FamilyLinkWindows.exe --uninstall          # remove them and the Google sign-in, and ask about the settings
FamilyLinkWindows.exe --uninstall --purge  # remove everything
```

`--setup` works in the terminal. For the installed program, [the parent's app](#the-parents-app) does the same in a window. Only signing in to Google opens a window from `--setup`, a browser that is used for nothing else. That needs somebody at the PC. It can be repeated at any time, to add, change or remove a Windows account, or to sign in again. What runs by hand has to be ended first.

## The installed services

The [installer](../../installer/README.md) runs `--install` and `--uninstall` with windows, and gets .NET when it is missing. Everything here applies to both ways.

`--install` creates the services `FamilyLinkWindows.reader` and `FamilyLinkWindows.decider`, and a Windows user `FamilyLinkWindows` for the reader. That is a standard user with a random password that nobody knows, and it is not offered on the sign-in screen. The reader runs a hidden browser as this user, so that a child's account cannot reach the Google sign-in. An update keeps the user, the sign-in and the settings.

After installing, use the icon of [the parent's app](#the-parents-app) next to the clock, or `--setup` **in a terminal with administrator rights**. That then sets up the installed program instead of what runs by hand, and says what applies now, how the last read went and whether the decider runs. The two have settings and a sign-in of their own.

- **Signing in always starts from scratch.** Windows needs the user's password to open the window, so the user gets a new one each time, which makes the old sign-in unreadable.
- **The .NET Desktop Runtime** has to be on the PC for the apps. `--install` changes nothing when it is missing, and says where to get it.
- **After changes of whom and what to read**, the reader starts again. The decider notices all changes within a few seconds.
- **The event log of Windows** (Event Viewer > Windows Logs > Application, source `FamilyLinkWindows`) says when reading fails and works again, when the reader falls silent, and whenever the decision for an account changes, such as when extra time begins. It also says when the rules are enabled or disabled. Everybody can read it, so it only names Windows accounts, and never the child or the device.
- **`--uninstall`** always deletes the Google sign-in. Windows usually only lets go of the user's folder after a restart. The user is switched off until then, and a task deletes both and itself at the next start of Windows. If the user `FamilyLinkWindows` is still there afterwards, use `--uninstall` again.
- **A user of that name that this program has not created** is never changed, and stops the installation.

## Locking

Nothing locks until a parent **enables the screen time rules** for a Windows account, in the parent's app or in `--setup` of the installed program. Both offer and refuse the same, so `--setup` below stands for both. **Disabling** them again takes one choice, without a question, and works within a few seconds. The account stays set up. Until the rules are enabled again:

- nothing locks the account, not even a parent's lock in Family Link,
- no time is counted, and the used time stays as it was. When the rules are enabled again on the same day, the count goes on from there,
- the child's app does not run,
- the event log goes on saying what bedtime, school time and a parent's lock would do, but only names the daily limit.

Enabling them asks first when that would lock the account right now, and explains what happens when the child's app has never run there.

When the rules do not allow using the PC, the decider disconnects the session of the account, which shows the sign-in screen of Windows. Programs stay open, and other accounts are not touched. Whoever signs in too early sees the desktop for less than about a second.

- **The sound is muted first**, as programs go on playing. That is done once, when the lock begins, and covers every sound output that is connected then, for everybody who uses the PC. The program never switches it on again, but Windows can, for example when a remote session connects to a new sound output. An account that is locked in the background, while somebody else uses the PC, is not muted.
- **Nothing stays locked by itself.** When the decider is stopped or removed, everybody can sign in again.
- **Whoever is at the PC cannot enable the rules for their own account**, also when another administrator approves, so that the only administrator of a PC is never locked out. Two administrators can still lock each other. Windows' safe mode is the way out, as the program does not run there.

### Extra time

A parent can let a child go on, before or after the PC has locked: `--setup` offers to **give extra time**, such as `15m`, `2h` or `1h 30m`, up to 24 hours at once. Until it ends, nothing locks the account: no bedtime, school time, daily limit, older lock in Family Link or grace period that has ended. Afterwards, all of them apply again.

- **It is added to the next lock**, or counts from now when the PC is locked. For the daily limit, the next lock is when the time would be used up without a break. `--setup` names the end before anything is saved, and giving more adds to that end.
- **It is offered** while the PC is locked, or would lock within 24 hours, and the rules are enabled.
- **It works without a connection**, and when the reader does not start, as the decider only needs the settings.
- **Locking the device in Family Link ends it**, when that is done after giving it. Unlocking the device brings back what is left. No other change in Family Link counts until it ends, such as an earlier bedtime.
- **The used time goes on counting**, so the event log can say "40 of 10 minutes". Bonus time of Family Link still does not count.
- **What the child does not use is lost.** `--setup` can also end it early.

It is not the bonus time of Family Link, which a parent gives to the followed device there.

### The daily limit

The decider counts how long each account is in use, and locks it when the daily limit of the followed device is used up. It opens again when the next day begins, at the hour that Family Link names, or when a parent raises the limit for today, gives bonus time or unlocks the device.

- **The time counts while the desktop is shown.** The lock screen, another account on the screen and standby do not count, and neither does bonus time.
- **It pauses after 5 minutes when nobody is there,** which can be changed in the [settings](#settings). Those minutes still count. Input with the mouse or the keyboard, any sound, and media that plays without one all tell that somebody is there. So music that is left on keeps the count going, and a game without sound that is played with a controller does not. Only the child's app can see this, so the time always counts when it does not run, as long as the rules are enabled.
- **It also counts without a limit.** When a parent sets one during the day, the time before counts too, as on the device.
- **The time on the PC is separate** from the time on the device, and each Windows account has its own, also when several follow the same device.
- **A device that nobody uses can be followed too,** for example to give several children the same rules. Family Link does not seem to offer bonus time for it, as its own time never runs out. Raise its limit for today instead.
- **An update, a restart or another sign-in to Google** give no time back. Only `--uninstall` forgets the used time.
- **`--setup`** and the event log say how much is used, such as "45 of 120 minutes".

## The child's app

While the rules are enabled for a Windows account, the decider runs [the child's app](../FamilyLinkWindows.ChildApp/README.md) in its session. An icon next to the clock says how much time is left, and until when. A click on it opens a window with the same. Its details, which are closed at first, say why the PC locks then, and how much is left of the daily limit, extra time and bonus time. These run at the same time, so they do not add up. Notifications warn 15, 5 and 1 minutes before, also before extra time ends. A lock that nobody could foresee, such as one by a parent, comes at once and without a warning. These times, and those for a parent below, can be changed in the [settings](#settings).

- **Sign in to the child's account once after enabling the rules.** Windows asks there whether the app may send urgent notifications. Without that, the warnings do not show up during a full-screen game. The child can change the answer later.
- **When the child ends the app**, it comes back after 2 seconds. When it keeps ending, it is only tried once a minute, and the event log says so. Locking does not depend on it.
- **While the rules cannot be read**, it asks the child to get a parent, after 30 minutes and then every hour. When the grace period is unlimited, only its window says so.
- **It learns nothing about the family.** The decider only tells it when and why the PC locks, and how much time is left today, through a connection that only this account can use. All that the app can tell the decider is whether somebody is at the PC.

## The parent's app

The decider also runs [the parent's app](../FamilyLinkWindows.ParentApp/README.md), in the session of each Windows account that is set as a parent. An icon next to the clock names the time that each child has left, and turns orange when a parent is needed. A notification says so too. A click on the icon opens a window with the state of every account, how reading Family Link goes, and what to do when it does not work.

Its buttons with a shield open the window for changes. Windows asks for the approval of an administrator then, and not again until that window is closed. So close it before a child uses the same Windows account. It has three pages:

- **Children**: extra time, enabling and disabling the rules, which restrictions apply, whom an account follows, adding and removing accounts, and keeping the last known rules for longer.
- **Settings**: both grace periods, the warnings, the pause of the count, the time zone, and who gets the app.
- **Google**: signing in, again or with another account, and the browser.

What else there is to know:

- **Whoever installs this version first gets the app**, if that account does not belong to a child. The window for changes and `--setup` can give it to others, and take it away. A standard account can have it too, and then needs the password of an administrator for changes. Over SSH, nobody gets it.
- **An account of a child never gets it.** Adding a parent's account as one of a child takes it away.
- **Without approval, it can only read.** The connection lets only this account read, and the decider reads nothing from it.
- **While the decider does not run, there is no icon.** `--setup` still works then, and `--status` says what is wrong.
- **An update ends the app and its window**, as Windows does not replace files that are in use. The app comes back by itself.
- **The used time can be a minute old** in the window for changes, as the decider only saves it that often.
- **Only in the file** are how often the services work, how often the child is asked to get a parent, and how long the reader may take to start. See the [settings](#settings).

## When the rules cannot be read

The last known rules keep applying, and it tries again every minute. This grace period starts with the first failed read. Starting the program or the PC again changes nothing about it. When it ends, the PC locks until the rules can be read again.

- **Offline**, when Family Link cannot be reached: 24 hours.
- **Needs a parent**, for everything else, such as an expired sign-in or a device that is gone: 24 hours. This stays the reason until a read works, so that unplugging the network does not change which of the two counts.
- **When the reader itself has stopped**, nobody notices a failed read. So the decider counts it as silent when it has not reported for 10 minutes longer than usual. The grace period is then the one that needs a parent, and starts at the last report.

After a start of Windows, the reader gets 2 minutes to report before its silence can lock the PC. Bedtime and a parent's lock apply at once.

While a grace period runs, and after it has ended, `--setup` offers to **keep the last known rules for longer**, such as `15m`, `2h` or `1h 30m`, as often as needed. That is added to the end of the grace period, or counts from now when that has passed, and applies to all accounts. Unlike with [extra time](#extra-time), bedtime and a parent's lock still apply. This also works while Family Link cannot be read or the reader does not start.

Rules that were never read restrict nothing.

## Settings

|                                                               | By hand                            | Installed                                 |
| ------------------------------------------------------------- | ---------------------------------- | ----------------------------------------- |
| `settings.json`                                               | `%LOCALAPPDATA%\FamilyLinkWindows` | `C:\ProgramData\FamilyLinkWindows\shared` |
| The sign-in, `last-rules.json`, `family.json`, `decider.json` | the same                           | `C:\ProgramData\FamilyLinkWindows\main`   |

Other standard accounts of the PC cannot read either place, and the second one needs administrator rights. **Do not share them:** `browser-edge` or `browser-chrome` holds the Google sign-in. To remove what was used by hand, delete its directory.

`settings.json` is written by `--setup` and by the parent's app, and can be changed by hand while the program is not running. For the installed program, use `--restart` afterwards, as only the decider notices such a change by itself:

| Setting            |                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| ------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `readEveryMinutes` | How often to read the rules: 5, or 1 to 1440                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| `browser`          | `edge`, or `chrome`. Each needs a sign-in of its own                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       |
| `timeZone`         | Where the hours of Family Link apply, confirmed in `--setup`. The one of Windows does not count, as a child can change it                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| `gracePeriod`      | `offlineHours` and `needsParentHours`: 24 each, or 0 to 8760, or `null` for unlimited. `readerStartMinutes`: 2, or 0 to 60. `extendedUntil`: set by "Keep the last known rules for longer"                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| `timing`           | `decideEverySeconds`: how often the decider looks at the rules and the clock, 5, or 1 to 60. `checkSessionsEveryMilliseconds`: how often it looks for an early sign-in while an account is locked, 250, or 100 to 5000. `warnMinutesBefore`: when to warn the child, `[15, 5, 1]`, or up to 10 numbers from 1 to 1440, or `[]` for never. `askForParentAfterMinutes`: when the child is asked to get a parent while the rules cannot be read, 30, or 0 to 1440. `askForParentEveryMinutes`: how often then, 60, or 1 to 1440. `pauseAfterMinutes`: after how long without a sign of somebody the time stops counting, 5, or 1 to 1440, or `null` for never |
| `assignments`      | The Windows accounts, each with the child and the followed device it belongs to                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| `enabled`          | In an assignment: whether the rules apply. Off, and only used by the installed program                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| `extraTime`        | In an assignment: the extra time that was given last, `givenAt` and `until`, or `null`. Set by `--setup`, and at most 2 days long                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| `enforce`          | In an assignment: which restrictions apply. `parentLock`, `bedtime` and `dailyLimit` are on, and `schoolTime` is off                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       |
| `parents`          | The Windows accounts that get the parent's app, or `null` until this version is installed by somebody at the PC                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |

`last-rules.json` holds the last known rules, and `family.json` the children with their addresses and devices, for `--setup` and the parent's app. Neither is meant to be changed by hand. A file that cannot be used is replaced at the next read. The reader notes every attempt to read in `last-rules.json`, also a failed one, so that the decider can tell when it has stopped. Settings from a version that had `lock` instead of `enabled` are refused. Rename it in the file, or set everything up again.

`decider.json` holds the used time of each account, and whether the child's app has run there before. The decider saves it every minute, and counts from zero when it cannot be used. By hand, nothing is counted, and the daily limit is only shown.

Accounts of a domain or a company are not offered.

## Layout

What the parent's app needs too, such as the settings, is in [`FamilyLinkWindows.Management`](../FamilyLinkWindows.Management/README.md).

| File                        |                                                                                                         |
| --------------------------- | ------------------------------------------------------------------------------------------------------- |
| `Program.cs`                | Decides between `--setup` and everything else                                                           |
| `ProgramSetup.cs`           | Starts the services, and says what else to do when installing                                           |
| `SetupCommand.cs`           | Runs `--setup`, for the installed program or for what runs by hand                                      |
| `Setup.cs`                  | Asks the parent whom to follow, and offers extra time and the switch for the rules                      |
| `SetupQuestions.cs`         | What is asked before installing and uninstalling                                                        |
| `ReaderLoop.cs`             | The work of the reader                                                                                  |
| `DeciderLoop.cs`            | The work of the decider, and what it reports                                                            |
| `UsedTime.cs`               | Counts the time on the PC                                                                               |
| `SessionLock.cs`            | Keeps accounts out of their sessions                                                                    |
| `WindowsSessions.cs`        | Lists and disconnects the sessions of Windows                                                           |
| `SessionApps.cs`            | Keeps the apps of the children and of the parents running, and tells them what applies                  |
| `WindowsSessionPrograms.cs` | Starts them in the sessions of their accounts, with the rights of these                                 |
| `AwayReport.cs`             | What the child's app reports about whether somebody is at the PC, and how long that is believed         |
| `InstallerEntry.cs`         | Keeps the entry of the installer under "Installed apps" right                                           |
| `AppPipe.cs`                | The connection to an app                                                                                |
| `AppSetup.cs`               | What the apps need on a PC: the .NET Desktop Runtime, names for their notifications, and a first parent |
| `ConsoleLog.cs`             | Shows what the services report when they run by hand                                                    |
