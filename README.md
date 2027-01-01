# FamilyLinkWindows

Limits how long a child can use a Windows PC: with a bedtime, a school time, a daily limit, and locks by a parent. Set them on the PC, or let the PC follow one of the child's devices in Google Family Link, or mix both.

> **Family Link is optional, and that part is unofficial and experimental.** Google offers no public Family Link API. This project uses the same private one as the Family Link website, which can change without notice, and using it may breach Google's terms of service. It is not affiliated with Google.

**Status:** early development. It locks the Windows account of a child when the rules do not allow using the PC, and warns the child before. Rules from Family Link go on for a while when it cannot be read. A parent sees next to the clock how much time is left, and can give extra time, disable the rules and change the settings in a window there. It counts the time on the PC for the daily limit, and pauses that when nobody is there.

---

Jump to section:

- [Usage](#usage)
- [Development](#development)
- [Contributing](#contributing)

# Usage

It needs 64-bit Windows 10 (version 2004) or newer. For Family Link, it also needs Microsoft Edge or Google Chrome. These are early versions for testing, best in a virtual machine.

1. **Download the installer** of the newest version from the [releases](https://github.com/ofzza/FamilyLinkWindows/releases). It is the file that ends with `-installer.exe`.
2. **Start it from your own Windows account**, and not from the one of a child. It gets .NET from Microsoft when that is missing.
3. **Choose "Set it up now"** on its last page, and sign in to Google as the parent. Later, the icon next to the clock leads to everything.
4. **Add the Windows account of your child**, and choose which of the child's devices the PC follows.
5. **Enable the rules** for that account. Nothing is locked before.

**Without Google**, skip steps 3 and 4. For now, that only works in a terminal with administrator rights:

```powershell
& "C:\Program Files\FamilyLinkWindows\FamilyLinkWindows.exe" --setup
```

It asks for the Windows account of your child. Then enter the hours, such as `mon-fri 21:00-07:00, sat-sun 22:30-08:00` for bedtime, or `daily 2h` for the daily limit. Everything else is there too, such as locking right now, and following a device later.

**Windows warns about it**, as the installer is not signed. When your browser holds the file back, choose to keep it. When Windows says that it has protected your PC, choose "More info" and then "Run anyway". Only do that with a file from the page above.

To update it, start a newer installer. To remove it, use "Installed apps" in the settings of Windows.

It adds a Windows user, two services and the icon. [Its README](./src/FamilyLinkWindows/README.md) explains what they do, the settings, and where everything is kept.

## Without the installer

Each release also has the program as a zip, which does the same in a terminal with administrator rights. It then needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0):

```powershell
FamilyLinkWindows.exe --install      # then use the icon next to the clock, or --setup
FamilyLinkWindows.exe --uninstall    # removes it again, and asks about the settings
```

It also runs by hand, without installing anything. That only shows what the PC would do:

```powershell
FamilyLinkWindows.exe --setup    # choose the Windows account of a child and its rules, or a device to follow
FamilyLinkWindows.exe            # show what would happen, and read Family Link every few minutes when it is used
```

# Development

Requires the .NET 10 SDK, and [DotNetSelfManagedService](https://github.com/ofzza/DotNetSelfManagedService) checked out next to this repository, in a directory of that name. [`ci.yml`](./.github/workflows/ci.yml) names the commit of it that the tests and the releases use.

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
| `installer/`                        | The installer, and the script that makes it and the zip                                         |
| `tests/`                            | The tests of each project                                                                       |

- `dotnet build FamilyLinkWindows.slnx` - builds every project.
- `dotnet test --solution FamilyLinkWindows.slnx` - runs every test project.

GitHub Actions runs restore, build and test on every pull request targeting, and every push to, `master` or `develop`, on both Ubuntu and Windows. The tests that need Windows or Edge are skipped on Ubuntu. A tag also makes a release, see [CONTRIBUTE.md](./CONTRIBUTE.md#making-a-release).

# Contributing

For reporting issues, contribution workflow and branching, see [CONTRIBUTE.md](./CONTRIBUTE.md).

MIT - see [LICENSE.md](./LICENSE.md). The program contains parts from others, which [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md) names with their licences.

The icon is not covered by that. It is a [free icon from Streamline](https://streamlinehq.com), with other colours, and a version of `family_link` from Google's [Material Symbols](https://github.com/google/material-design-icons) (Apache 2.0).
