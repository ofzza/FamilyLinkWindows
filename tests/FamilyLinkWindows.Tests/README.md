# FamilyLinkWindows.Tests

Tests of [`FamilyLinkWindows`](../../src/FamilyLinkWindows/README.md). They use invented children and devices, and change nothing on the PC. Only `RealInstallationTests` does, and it only runs on GitHub.

| File                       |                                                                                                                                                                                                               |
| -------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `DeciderTests.cs`          | The reader and the decider together, through real files, minute by minute                                                                                                                                     |
| `LockingTests.cs`          | Who is locked and when, with stand-ins for the sessions. On Windows, the real ones are only listed                                                                                                            |
| `DailyLimitTests.cs`       | Counting the time on the PC, its file, and locking when it is used up                                                                                                                                         |
| `SessionAppsTests.cs`      | When the apps are started and what they are told, with a stand-in. On Windows, also the real connection, and the real apps without showing them                                                               |
| `SetupOfInstalledTests.cs` | `--setup` with the installed reader                                                                                                                                                                           |
| `SetupTests.cs`            | The questions of `--setup`, with a stand-in for the terminal                                                                                                                                                  |
| `ReaderLoopTests.cs`       | The work of the installed reader, its files and what it logs                                                                                                                                                  |
| `SetupQuestionsTests.cs`   | The questions before installing and uninstalling                                                                                                                                                              |
| `RealInstallationTests.cs` | Installs, updates and removes the real program, in a terminal and with the real installer. Only on GitHub                                                                                                     |
| `InstallerEntryTests.cs`   | That the installer and the program use the same names                                                                                                                                                         |
| `ProgramTests.cs`          | The real program, as far as that changes nothing. Mostly Windows only                                                                                                                                         |
| `FakeSessions.cs`          | A stand-in for the sessions of Windows. Those for Family Link, for the user and the service, and for the clock are in [`FamilyLinkWindows.Management.Tests`](../FamilyLinkWindows.Management.Tests/README.md) |
