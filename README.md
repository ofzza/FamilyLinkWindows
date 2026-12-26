# FamilyLinkWindows

Applies a child's Google Family Link screen-time rules to a Windows PC. The PC follows the rules of one of the child's Family Link devices: bedtime, school time, the daily limit, and locks and bonus time set by a parent.

> **Unofficial and experimental.** Google offers no public Family Link API. This project uses the same private one as the Family Link website, which can change without notice, and using it may breach Google's terms of service. It is not affiliated with Google.

**Status:** early development. The part that decides on access exists. Reading the rules from Family Link has been proven in a prototype. Nothing locks a PC yet.

---

Jump to section:

- [Usage](#usage)
- [Development](#development)
- [Contributing](#contributing)

# Usage

There is no installable version yet.

# Development

Requires the .NET 10 SDK.

| Path                           |                                                          |
| ------------------------------ | -------------------------------------------------------- |
| `src/FamilyLink.Core/`         | Decides whether a device may be used now, and until when |
| `tests/FamilyLink.Core.Tests/` | Its tests                                                |

- `dotnet build FamilyLinkWindows.slnx` - builds every project.
- `dotnet test --solution FamilyLinkWindows.slnx` - runs every test project.

GitHub Actions runs restore, build and test on every pull request targeting, and every push to, `master` or `develop`, on both Ubuntu and Windows.

# Contributing

For reporting issues, contribution workflow and branching, see [CONTRIBUTE.md](./CONTRIBUTE.md).

MIT - see [LICENSE.md](./LICENSE.md).
