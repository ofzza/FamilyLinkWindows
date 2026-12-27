# FamilyLinkWindows

The program. For now, it runs by hand only, and shows what the PC would do without locking anything (a dry run). It is built on [`DotNetSelfManagedService`](https://github.com/ofzza/DotNetSelfManagedService), so it can become a service later.

```powershell
FamilyLinkWindows.exe --setup    # sign in to Google, and choose which child and device the PC follows
FamilyLinkWindows.exe            # read the rules every few minutes, and show what would happen
```

`--setup` works in the terminal. Only signing in to Google opens a window, a browser that is used for nothing else. That needs somebody at the PC. It can be repeated at any time, to add, change or remove a Windows account, or to sign in again. The dry run has to be ended first.

## When the rules cannot be read

The last known rules keep applying, and it tries again every minute. This grace period starts with the first failed read. Starting the program or the PC again changes nothing about it. When it ends, the PC would lock until the rules can be read again.

- **Offline**, when Family Link cannot be reached: 24 hours.
- **Needs a parent**, for everything else, such as an expired sign-in or a device that is gone: 24 hours. This stays the reason until a read works, so that unplugging the network does not change which of the two counts.

Rules that were never read restrict nothing.

## Settings

Everything is kept in `%LOCALAPPDATA%\FamilyLinkWindows`, which other standard accounts of the PC cannot read. **Do not share that directory:** `browser-edge` or `browser-chrome` in it holds the Google sign-in. To remove everything, delete it.

`settings.json` is written by `--setup`, and can be changed by hand while the program is not running:

| Setting            |                                                                                                                           |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------- |
| `readEveryMinutes` | How often to read the rules: 5, or 1 to 1440                                                                              |
| `browser`          | `edge`, or `chrome`. Each needs a sign-in of its own                                                                      |
| `timeZone`         | Where the hours of Family Link apply, confirmed in `--setup`. The one of Windows does not count, as a child can change it |
| `gracePeriod`      | `offlineHours` and `needsParentHours`: 24 each, or 0 to 8760, or `null` for unlimited                                     |
| `assignments`      | The Windows accounts, each with the child and the followed device it belongs to                                           |
| `enforce`          | In an assignment: which restrictions apply. `parentLock`, `bedtime` and `dailyLimit` are on, and `schoolTime` is off      |

`last-rules.json` holds the last known rules, and is not meant to be changed by hand. A file that cannot be used is reported and replaced.

The daily limit is only shown for now, as the program does not count the time on the PC yet. Accounts of a domain or a company are not offered.

## Layout

| File                 |                                                           |
| -------------------- | --------------------------------------------------------- |
| `Program.cs`         | Decides between `--setup` and the dry run                 |
| `Setup.cs`           | Asks the parent whom to follow                            |
| `Settings.cs`        | The settings file, and which restrictions apply           |
| `DataDirectory.cs`   | Where everything is kept, for one running copy at a time  |
| `LastRules.cs`       | Keeps the last known rules in a file                      |
| `DryRun.cs`          | Reads the rules every few minutes, and shows what applies |
| `DecisionText.cs`    | Says in words what the PC would do                        |
| `WindowsAccounts.cs` | Lists the accounts of the PC                              |
