# FamilyLinkWindows.Tests

Tests of [`FamilyLinkWindows`](../../src/FamilyLinkWindows/README.md). They use invented children and devices, and change nothing on the PC. Only `RealInstallationTests` does, and it only runs on GitHub.

| File                                                           |                                                                                                        |
| -------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------ |
| `DeciderTests.cs`                                              | The reader and the decider together, through real files, minute by minute                              |
| `LockingTests.cs`                                              | Who is locked and when, with stand-ins for the sessions. On Windows, the real ones are only listed     |
| `TimeInputTests.cs`                                            | How a parent can write an amount of time                                                               |
| `DecisionTextTests.cs`                                         | How a decision is said in words                                                                        |
| `SetupTests.cs`                                                | The questions of `--setup`, with a stand-in for the terminal                                           |
| `LastRulesTests.cs`                                            | The file with the last known rules                                                                     |
| `SettingsTests.cs`                                             | The settings file and its directory                                                                    |
| `WindowsAccountsTests.cs`                                      | The real accounts of the PC. Windows only                                                              |
| `ReaderLoopTests.cs`                                           | The work of the installed reader, its files and what it logs                                           |
| `InstalledReaderTests.cs`                                      | `--setup` with the installed reader, and signing in, with a failure at each step                       |
| `ReaderAccountTests.cs`                                        | Creating and removing the user of the reader, with a failure at each step                              |
| `SetupQuestionsTests.cs`                                       | The questions before installing and uninstalling                                                       |
| `WindowsReaderUserTests.cs`                                    | The task that Windows runs after uninstalling, without running it                                      |
| `RealInstallationTests.cs`                                     | Installs, updates and removes the real program. Only on GitHub                                         |
| `ProgramTests.cs`                                              | The real program, as far as that changes nothing. Mostly Windows only                                  |
| `FakeReader.cs`, `FakeWindows.cs`, `FakeTime.cs`, `Samples.cs` | Stand-ins for Family Link, for the user and the service, and for the clock, and what several tests use |
