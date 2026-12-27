# FamilyLinkWindows

Applies a child's Google Family Link screen-time rules to a Windows PC. The PC follows the rules of one of the child's Family Link devices: bedtime, school time, the daily limit, and locks and bonus time set by a parent.

> **Unofficial and experimental.** Google offers no public Family Link API. This project uses the same private one as the Family Link website, which can change without notice, and using it may breach Google's terms of service. It is not affiliated with Google.

**Status:** early development. It reads the rules from Family Link, keeps the last known ones while that does not work, and shows what the PC would do. It can be installed to read them in the background, but nothing locks a PC yet.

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

It can also be installed, which adds a Windows user and a service that reads the rules in the background. **Nothing uses them yet**, so this is only of use for testing, best in a virtual machine:

```powershell
FamilyLinkWindows.exe --install      # then use --setup in a terminal with administrator rights
FamilyLinkWindows.exe --uninstall    # removes it again, and asks about the settings
```

It needs Windows with Microsoft Edge, and the .NET 10 runtime. [Its README](./src/FamilyLinkWindows/README.md) explains the settings and where they are kept.

# Development

Requires the .NET 10 SDK, and [DotNetSelfManagedService](https://github.com/ofzza/DotNetSelfManagedService) checked out next to this repository, in a directory of that name.

| Path                     |                                                               |
| ------------------------ | ------------------------------------------------------------- |
| `src/FamilyLink.Core/`   | Decides whether a device may be used now, and until when      |
| `src/FamilyLink.Reader/` | Reads the rules from Family Link, through a signed-in browser |
| `src/FamilyLinkWindows/` | The program: setup, settings, the dry run and the reader      |
| `tests/`                 | The tests of each project                                     |

- `dotnet build FamilyLinkWindows.slnx` - builds every project.
- `dotnet test --solution FamilyLinkWindows.slnx` - runs every test project.

GitHub Actions runs restore, build and test on every pull request targeting, and every push to, `master` or `develop`, on both Ubuntu and Windows. The tests that need Windows or Edge are skipped on Ubuntu.

# Contributing

For reporting issues, contribution workflow and branching, see [CONTRIBUTE.md](./CONTRIBUTE.md).

MIT - see [LICENSE.md](./LICENSE.md).
