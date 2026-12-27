# FamilyLinkWindows.Tests

Tests of [`FamilyLinkWindows`](../../src/FamilyLinkWindows/README.md). They use invented children and devices, and change nothing on the PC.

| File                           |                                                                       |
| ------------------------------ | --------------------------------------------------------------------- |
| `DryRunTests.cs`               | What is shown, when, and which restrictions apply                     |
| `SetupTests.cs`                | The questions of `--setup`, with a stand-in for the terminal          |
| `LastRulesTests.cs`            | The file with the last known rules                                    |
| `SettingsTests.cs`             | The settings file and its directory                                   |
| `WindowsAccountsTests.cs`      | The real accounts of the PC. Windows only                             |
| `ProgramTests.cs`              | The real program. Mostly Windows only, and `--install` only on GitHub |
| `FakeReader.cs`, `FakeTime.cs` | Stand-ins for Family Link and the clock                               |
