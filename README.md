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

There is no version to download yet, but you can make the installer yourself with [`installer/build.ps1`](./installer/README.md). It needs 64-bit Windows 10 (version 2004) or newer, with Microsoft Edge or Google Chrome. This is for testing, best in a virtual machine.

1. **Sign in to your own Windows account**, and not to the one of a child, and start the installer. It is not signed, so Windows warns about an unknown publisher. The installer gets .NET from Microsoft when that is missing.
2. **Choose "Set it up now"** on its last page, and sign in to Google as the parent. Later, the icon next to the clock leads to everything.
3. **Add the Windows account of your child**, and choose which of the child's devices the PC follows.
4. **Enable the rules** for that account. Nothing is locked before.

To update it, start a newer installer. To remove it, use "Installed apps" in the settings of Windows.

It adds a Windows user, two services and the icon. [Its README](./src/FamilyLinkWindows/README.md) explains what they do, the settings, and where everything is kept.

## Without the installer

The program does the same in a terminal with administrator rights. It then needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
FamilyLinkWindows.exe --install      # then use the icon next to the clock, or --setup
FamilyLinkWindows.exe --uninstall    # removes it again, and asks about the settings
```

It also runs by hand, without installing anything. That only shows what the PC would do:

```powershell
FamilyLinkWindows.exe --setup    # sign in to Google, and choose which child and device the PC follows
FamilyLinkWindows.exe            # read the rules every few minutes, and show what would happen
```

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
| `installer/`                        | The installer, and the script that makes it                                                     |
| `tests/`                            | The tests of each project                                                                       |

- `dotnet build FamilyLinkWindows.slnx` - builds every project.
- `dotnet test --solution FamilyLinkWindows.slnx` - runs every test project.

GitHub Actions runs restore, build and test on every pull request targeting, and every push to, `master` or `develop`, on both Ubuntu and Windows. The tests that need Windows or Edge are skipped on Ubuntu.

# Contributing

For reporting issues, contribution workflow and branching, see [CONTRIBUTE.md](./CONTRIBUTE.md).

MIT - see [LICENSE.md](./LICENSE.md).

The icon is not covered by that. It is a [free icon from Streamline](https://streamlinehq.com), with other colours, and a version of `family_link` from Google's [Material Symbols](https://github.com/google/material-design-icons) (Apache 2.0).
