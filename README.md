# FamilyLinkWindows

Applies a child's Google Family Link screen-time rules to a Windows PC. The PC follows the rules of one of the child's Family Link devices: bedtime, school time, the daily limit, and locks and bonus time set by a parent.

> **Unofficial and experimental.** Google offers no public Family Link API. This project uses the same private one as the Family Link website, which can change without notice, and using it may breach Google's terms of service. It is not affiliated with Google.

**Status:** early development. It reads the rules from Family Link, keeps the last known ones while that does not work, and shows what the PC would do. Installed, it can also lock a Windows account, and warns the child before. A parent sees next to the clock how much time is left, and can give extra time, disable the rules and change the settings in a window there. It counts the time on the PC for the daily limit, and pauses that when nobody is there.

---

Jump to section:

- [Usage](#usage)
- [Development](#development)
- [Contributing](#contributing)

# Usage

There is no version to download yet. You can build it and run it by hand, which only shows what the PC would do:

```powershell
FamilyLinkWindows.exe --setup    # sign in to Google, and choose which child and device the PC follows
FamilyLinkWindows.exe            # read the rules every few minutes, and show what would happen
```

It can also be installed, which adds a Windows user and two services. They report in the event log what the PC would do, and only lock an account once you enable the rules for it. After installing, an icon next to the clock leads to everything else: signing in to Google, choosing which Windows account belongs to which child, and enabling the rules. This is for testing, best in a virtual machine:

```powershell
FamilyLinkWindows.exe --install      # in a terminal with administrator rights, then use the icon next to the clock, or --setup
FamilyLinkWindows.exe --uninstall    # removes it again, and asks about the settings
```

It needs Windows with Microsoft Edge, and the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). [Its README](./src/FamilyLinkWindows/README.md) explains the settings and where they are kept.

# Development

Requires the .NET 10 SDK, and [DotNetSelfManagedService](https://github.com/ofzza/DotNetSelfManagedService) checked out next to this repository, in a directory of that name.

| Path                                |                                                                                                 |
| ----------------------------------- | ----------------------------------------------------------------------------------------------- |
| `src/FamilyLink.Core/`              | Decides whether a device may be used now, and until when                                        |
| `src/FamilyLink.Reader/`            | Reads the rules from Family Link, through a signed-in browser                                   |
| `src/FamilyLinkWindows/`            | The program: setup, the reader and the decider                                                  |
| `src/FamilyLinkWindows.ChildApp/`   | The child's app, which shows the time left and warns before a lock                              |
| `src/FamilyLinkWindows.Management/` | What the program and the parent's app share: settings, decisions, and the control of the reader |
| `src/FamilyLinkWindows.Messages/`   | What the decider tells the apps, and what these say                                             |
| `src/FamilyLinkWindows.ParentApp/`  | The parent's app, which shows the state and changes everything                                  |
| `assets/`                           | The icon of the programs, and the script that makes its Windows files                           |
| `tests/`                            | The tests of each project                                                                       |

- `dotnet build FamilyLinkWindows.slnx` - builds every project.
- `dotnet test --solution FamilyLinkWindows.slnx` - runs every test project.

GitHub Actions runs restore, build and test on every pull request targeting, and every push to, `master` or `develop`, on both Ubuntu and Windows. The tests that need Windows or Edge are skipped on Ubuntu.

# Contributing

For reporting issues, contribution workflow and branching, see [CONTRIBUTE.md](./CONTRIBUTE.md).

MIT - see [LICENSE.md](./LICENSE.md).

The icon is not covered by that. It is a [free icon from Streamline](https://streamlinehq.com), with other colours, and a version of `family_link` from Google's [Material Symbols](https://github.com/google/material-design-icons) (Apache 2.0).
