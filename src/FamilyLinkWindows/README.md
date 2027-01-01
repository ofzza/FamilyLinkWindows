# FamilyLinkWindows

The program. It has two services: the **decider** decides from the rules what the PC does, with full rights, and the **reader** reads Family Link with few rights, for those who use it. The rules are set on the PC, or come from a device of the child in Family Link, or both. It locks the Windows accounts for which a parent has enabled the screen time rules, and only reports what it would do for all others (a dry run). By hand, both run in one window and work in the same way, but nothing is ever locked. It is built on [`DotNetSelfManagedService`](https://github.com/ofzza/DotNetSelfManagedService), which describes the other flags.

```powershell
FamilyLinkWindows.exe --setup              # choose the Windows account of a child and its rules, or a device to follow
FamilyLinkWindows.exe                      # run both services in this window, and show what would happen
FamilyLinkWindows.exe --install            # install both services, or update them
FamilyLinkWindows.exe --uninstall          # remove them and the Google sign-in, and ask about the settings
FamilyLinkWindows.exe --uninstall --purge  # remove everything
```

`--setup` works in the terminal, and can be used at any time. What runs by hand has to be ended first. It asks for the time zone and the Windows account of the child, and then shows a menu with every account. Each account has a menu of its own, for its rules, for what can be done at once, and for Family Link. Every change is saved at once, and a change that would lock the account right now asks first. Only signing in to Google opens a window, a browser that is used for nothing else, so that needs somebody at the PC.

For the installed program, [the parent's app](#the-parents-app) does the same in a window, except that it cannot change yet where the rules come from, or what is set on the PC.

## Where the rules come from

Bedtime, school time and the daily limit of an account each have a **source**: they are off, set on this PC, or taken from Family Link. A new account has the PC as the source of everything and no hours yet, so nothing is restricted.

**On this PC**, a week is one line with the days and their hours. `--setup` shows it in the same way, and says what is wrong when it does not understand something:

| Example                                    |                                                                                   |
| ------------------------------------------ | --------------------------------------------------------------------------------- |
| `mon-fri 21:00-07:00, sat-sun 22:30-08:00` | Hours that go past midnight belong to the day on which they begin                 |
| `sun-thu 21:00-07:00`                      | A range can go past the end of a week. Days that are not named have no bedtime    |
| `mon, wed 2h, sat-sun 3h 30m`              | For the daily limit, an amount of time. `0m` allows nothing, and no limit is none |
| `daily 2h`                                 | Every day                                                                         |
| `none`                                     | Deletes what was set                                                              |

Each day has one bedtime and one school time at most. A rule that is switched off keeps its hours. A new day of a limit that is set on the PC begins at 06:00, so that a child who is still up at midnight gets no new time. That can be changed.

**From Family Link** is possible once somebody has signed in to Google, and the account follows a device of a child there. When a parent chooses the first device, `--setup` asks whether to use everything from there. Otherwise, each rule can be taken from there on its own. Whether a parent's locks, unlocks and bonus time in Family Link count is one more choice.

- **Locking and unlocking** work the same on the PC and in Family Link. A lock lasts until a parent lifts it, and an unlock lifts what restricts the account at that moment, but not what begins later. The newest one counts, wherever it was made.
- **Back to the PC**, a rule begins with the hours that it had in Family Link last. When others were set on the PC before, `--setup` asks which ones to keep.
- **Stop using Family Link** deletes the Google sign-in, and moves every rule to the PC in this way. A rule that was off stays off, and a lock stays too.
- **Before Family Link was read** for the first time, what is set on the PC applies already.
- **Without Family Link**, nobody is asked for Google, no browser runs, and there is no [grace period](#when-the-rules-cannot-be-read), as no rule can get too old.

## The installed services

The [installer](../../installer/README.md) runs `--install` and `--uninstall` with windows, and gets .NET when it is missing. Everything here applies to both ways.

`--install` creates the services `FamilyLinkWindows.reader` and `FamilyLinkWindows.decider`, and a Windows user `FamilyLinkWindows` for the reader. That is a standard user with a random password that nobody knows, and it is not offered on the sign-in screen. The reader runs a hidden browser as this user, so that a child's account cannot reach the Google sign-in. Until somebody signs in, it rests, and starts no browser. An update keeps the user, the sign-in and the settings.

After installing, use the icon of [the parent's app](#the-parents-app) next to the clock, or `--setup` **in a terminal with administrator rights**. That then sets up the installed program instead of what runs by hand, and says what applies now, how the last read went and whether the decider runs. The two have settings and a sign-in of their own.

- **Signing in always starts from scratch.** Windows needs the user's password to open the window, so the user gets a new one each time, which makes the old sign-in unreadable.
- **The .NET Desktop Runtime** has to be on the PC for the apps. `--install` changes nothing when it is missing, and says where to get it.
- **After changes of whom and what to read**, the reader starts again. The decider notices all changes within a few seconds.
- **The event log of Windows** (Event Viewer > Windows Logs > Application, source `FamilyLinkWindows`) says when reading fails and works again, when the reader falls silent, and whenever the decision for an account changes, such as when extra time begins. It also says when the rules are enabled or disabled, and that Family Link is not used. Everybody can read it, so it only names Windows accounts, and never the child or the device.
- **`--uninstall`** always deletes the Google sign-in. Windows usually only lets go of the user's folder after a restart. The user is switched off until then, and a task deletes both and itself at the next start of Windows. If the user `FamilyLinkWindows` is still there afterwards, use `--uninstall` again.
- **A user of that name that this program has not created** is never changed, and stops the installation.

## Locking

Nothing locks until a parent **enables the screen time rules** for a Windows account, in the parent's app or in `--setup` of the installed program. Both offer and refuse the same, so `--setup` below stands for both. **Disabling** them again takes one choice, without a question, and works within a few seconds. The account stays set up. Until the rules are enabled again:

- nothing locks the account, not even a parent's lock,
- no time is counted, and the used time stays as it was. When the rules are enabled again on the same day, the count goes on from there,
- the child's app does not run,
- the event log goes on saying what bedtime, school time and a parent's lock would do, but only names the daily limit.

Enabling them asks first when that would lock the account right now, and explains what happens when the child's app has never run there.

When the rules do not allow using the PC, the decider disconnects the session of the account, which shows the sign-in screen of Windows. Programs stay open, and other accounts are not touched. Whoever signs in too early sees the desktop for less than about a second.

- **The sound is muted first**, as programs go on playing. That is done once, when the lock begins, and covers every sound output that is connected then, for everybody who uses the PC. The program never switches it on again, but Windows can, for example when a remote session connects to a new sound output. An account that is locked in the background, while somebody else uses the PC, is not muted.
- **Nothing stays locked by itself.** When the decider is stopped or removed, everybody can sign in again.
- **Whoever is at the PC cannot enable the rules for their own account**, also when another administrator approves, so that the only administrator of a PC is never locked out. Two administrators can still lock each other. Windows' safe mode is the way out, as the program does not run there.

### Extra time

A parent can let a child go on, before or after the PC has locked: `--setup` offers to **give extra time**, such as `15m`, `2h` or `1h 30m`, up to 24 hours at once. Until it ends, nothing locks the account: no bedtime, school time, daily limit, older lock or grace period that has ended. Afterwards, all of them apply again.

- **It is added to the next lock**, or counts from now when the PC is locked. For the daily limit, the next lock is when the time would be used up without a break. `--setup` names the end before anything is saved, and giving more adds to that end.
- **It is offered** while the PC is locked, or would lock within 24 hours, and the rules are enabled.
- **It works without a connection**, and when the reader does not start, as the decider only needs the settings.
- **A lock ends it**, on the PC or in Family Link, when that is done after giving it. Unlocking brings back what is left. No other change of a rule counts until it ends, such as an earlier bedtime.
- **The used time goes on counting**, so the event log can say "40 of 10 minutes". Bonus time of Family Link still does not count.
- **What the child does not use is lost.** `--setup` can also end it early.

It is not the bonus time of Family Link, which a parent gives to the followed device there.

### The daily limit

The decider counts how long each account is in use, and locks it when the daily limit is used up. It opens again when the next day begins, or when a parent raises the limit for today, gives extra time or bonus time, or unlocks the account or the device. A limit that is set on the PC begins again at the hour in the [settings](#settings), and one from Family Link at the hour that Family Link names.

- **The time counts while the desktop is shown.** The lock screen, another account on the screen and standby do not count, and neither does bonus time.
- **It pauses after 5 minutes when nobody is there,** which can be changed in the [settings](#settings). Those minutes still count. Input with the mouse or the keyboard, any sound, and media that plays without one all tell that somebody is there. So music that is left on keeps the count going, and a game without sound that is played with a controller does not. Only the child's app can see this, so the time always counts when it does not run, as long as the rules are enabled.
- **It also counts without a limit.** When a parent sets one during the day, the time before counts too, as on the device.
- **The time on the PC is separate** from the time on a followed device, and each Windows account has its own, also when several follow the same device.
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

The decider also runs [the parent's app](../FamilyLinkWindows.ParentApp/README.md), in the session of each Windows account that is set as a parent. An icon next to the clock names the time that each child has left, and turns orange when a parent is needed. A notification says so too. Both only happen when a rule comes from Family Link. A click on the icon opens a window with the state of every account, how reading Family Link goes, and what to do when it does not work.

Its buttons with a shield open the window for changes. Windows asks for the approval of an administrator then, and not again until that window is closed. So close it before a child uses the same Windows account. It has three pages:

- **Children**: extra time, enabling and disabling the rules, whom an account follows, adding and removing accounts, and keeping the last known rules for longer. For now, an account is added there with a device to follow. What is set on the PC, and where each rule comes from, can only be changed in `--setup`.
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

This only concerns accounts that take something from Family Link. What is set on the PC always applies for all others. The last known rules keep applying, and it tries again every minute. This grace period starts with the first failed read. Starting the program or the PC again changes nothing about it. When it ends, the PC locks until the rules can be read again.

- **Offline**, when Family Link cannot be reached: 24 hours.
- **Needs a parent**, for everything else, such as an expired sign-in or a device that is gone: 24 hours. This stays the reason until a read works, so that unplugging the network does not change which of the two counts.
- **When the reader itself has stopped**, nobody notices a failed read. So the decider counts it as silent when it has not reported for 10 minutes longer than usual. The grace period is then the one that needs a parent, and starts at the last report.

After a start of Windows, the reader gets 2 minutes to report before its silence can lock the PC. Everything else applies at once.

While a grace period runs, and after it has ended, `--setup` offers to **keep the last known rules for longer**, such as `15m`, `2h` or `1h 30m`, as often as needed. That is added to the end of the grace period, or counts from now when that has passed, and applies to all accounts that take something from Family Link. Unlike with [extra time](#extra-time), bedtime and a parent's lock still apply. This also works while Family Link cannot be read or the reader does not start.

What was never read restricts nothing. Everything that is set on the PC applies anyway.

## Settings

|                                                               | By hand                            | Installed                                 |
| ------------------------------------------------------------- | ---------------------------------- | ----------------------------------------- |
| `settings.json`                                               | `%LOCALAPPDATA%\FamilyLinkWindows` | `C:\ProgramData\FamilyLinkWindows\shared` |
| The sign-in, `last-rules.json`, `family.json`, `decider.json` | the same                           | `C:\ProgramData\FamilyLinkWindows\main`   |

Other standard accounts of the PC cannot read either place, and the second one needs administrator rights. **Do not share them:** `browser-edge` or `browser-chrome` holds the Google sign-in. To remove what was used by hand, delete its directory.

`settings.json` is written by `--setup` and by the parent's app, and can be changed by hand while the program is not running. For the installed program, use `--restart` afterwards, as only the decider notices such a change by itself:

| Setting                               |                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| ------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `useFamilyLink`                       | Whether Family Link is used at all. Off until somebody signs in with `--setup` or the parent's app. Without it, no account can take something from there                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| `readEveryMinutes`                    | How often to read Family Link: 5, or 1 to 1440                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| `browser`                             | `edge`, or `chrome`. Each needs a sign-in of its own                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                       |
| `timeZone`                            | Where the hours of the rules apply, confirmed in `--setup`. The one of Windows does not count, as a child can change it                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| `dayBegins`                           | When a new day begins for a daily limit that is set on the PC: `06:00`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| `gracePeriod`                         | `offlineHours` and `needsParentHours`: 24 each, or 0 to 8760, or `null` for unlimited. `readerStartMinutes`: 2, or 0 to 60. `extendedUntil`: set by "Keep the last known rules for longer"                                                                                                                                                                                                                                                                                                                                                                                                                                                                 |
| `timing`                              | `decideEverySeconds`: how often the decider looks at the rules and the clock, 5, or 1 to 60. `checkSessionsEveryMilliseconds`: how often it looks for an early sign-in while an account is locked, 250, or 100 to 5000. `warnMinutesBefore`: when to warn the child, `[15, 5, 1]`, or up to 10 numbers from 1 to 1440, or `[]` for never. `askForParentAfterMinutes`: when the child is asked to get a parent while the rules cannot be read, 30, or 0 to 1440. `askForParentEveryMinutes`: how often then, 60, or 1 to 1440. `pauseAfterMinutes`: after how long without a sign of somebody the time stops counting, 5, or 1 to 1440, or `null` for never |
| `assignments`                         | The Windows accounts, each with its rules                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| `follows`                             | In an assignment: the `child` and the `device` in Family Link whose rules can be used, or `null`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| `enabled`                             | In an assignment: whether the rules apply. Off, and only used by the installed program                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
| `bedtime`, `schoolTime`, `dailyLimit` | In an assignment: the `source`, which is `off`, `pc` or `familyLink`, and the week `onPc`, in [words](#where-the-rules-come-from). The week stays when the source is another                                                                                                                                                                                                                                                                                                                                                                                                                                                                               |
| `familyLinkActions`                   | In an assignment: whether a parent's locks, unlocks and bonus time in Family Link count                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                    |
| `parentAction`                        | In an assignment: the last lock or unlock on the PC, with its time, or `null`. Set by `--setup`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| `extraTime`                           | In an assignment: the extra time that was given last, `givenAt` and `until`, or `null`. Set by `--setup`, and at most 2 days long                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |
| `parents`                             | The Windows accounts that get the parent's app, or `null` until this version is installed by somebody at the PC                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |

`last-rules.json` holds the last known rules, and `family.json` the children with their addresses and devices, for `--setup` and the parent's app. Neither is meant to be changed by hand. A file that cannot be used is replaced at the next read. The reader notes every attempt to read in `last-rules.json`, also a failed one, so that the decider can tell when it has stopped. Settings from before rules could be set on the PC, with `enforce` or `followedDevice`, are refused. Delete the file, and set everything up again.

`decider.json` holds the used time of each account, and whether the child's app has run there before. The decider saves it every minute, and counts from zero when it cannot be used. By hand, nothing is counted, and the daily limit is only shown.

Accounts of a domain or a company are not offered.

## Layout

What the parent's app needs too, such as the settings, is in [`FamilyLinkWindows.Management`](../FamilyLinkWindows.Management/README.md).

| File                        |                                                                                                         |
| --------------------------- | ------------------------------------------------------------------------------------------------------- |
| `Program.cs`                | Decides between `--setup` and everything else                                                           |
| `ProgramSetup.cs`           | Starts the services, and says what else to do when installing                                           |
| `SetupCommand.cs`           | Runs `--setup`, for the installed program or for what runs by hand                                      |
| `Setup.cs`                  | The main menu, adding an account, and what applies to every account                                     |
| `Setup.Account.cs`          | The menu of one account: its rules, locks and extra time                                                |
| `Setup.FamilyLink.cs`       | Signing in, following a device, and ending that                                                         |
| `Terminal.cs`               | Asks a question in the terminal until the answer makes sense                                            |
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
