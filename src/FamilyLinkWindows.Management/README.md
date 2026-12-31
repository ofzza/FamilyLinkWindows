# FamilyLinkWindows.Management

What the [program](../FamilyLinkWindows/README.md) and the [parent's app](../FamilyLinkWindows.ParentApp/README.md) both need: the settings and the other files, what applies to an account, and the control of the installed reader. It is a library of its own because the program puts the parent's app into its folder, so neither can refer to the other.

- **`Settings`** is `settings.json`. A change always reads the file again first (`Settings.Change`), as the window for changes can be open for hours while `--setup` or another parent changes something.
- **`InstalledReader`** changes the settings of the installed program. `ChangeForDecider` is for what only the decider needs, and works without Family Link and without the reader. `Change` also starts the reader again, for whom and what to read.
- **`ParentActions`** holds the rules for extra time and for keeping the last known rules longer, so that `--setup` and the parent's app give the same.
- **`ParentControl`** is everything that the window for changes does, without the window. What needs a question first comes back as an `Objection`, and what cannot be done at all as one that refuses.
- **`SettingsForm`** turns what a parent types into settings, or says which field cannot be used.
- **`ParentStates`** makes the message to the parent's app from the settings and the last report.
- **`SessionUser`** finds who is at the PC. That is not always who runs the program, as a parent with a standard account approves with the password of an administrator.

Nothing here writes to a terminal or shows a window. Most of it is tested on every system, and what needs Windows is marked with `SupportedOSPlatform`.

## Layout

| File                      |                                                                                   |
| ------------------------- | --------------------------------------------------------------------------------- |
| `Settings.cs`             | The settings file, which restrictions apply, and who gets the parent's app        |
| `SettingsForm.cs`         | The settings as a parent types them                                               |
| `DataDirectory.cs`        | Where everything is kept, for one running copy at a time                          |
| `Installation.cs`         | Describes the services to the library, and finds the directories of the installed |
| `RulesTracker.cs`         | Reads the rules, and keeps the last known ones when that fails                    |
| `LastRules.cs`            | Keeps the last known rules in a file, and how the last read went                  |
| `FamilyFile.cs`           | Keeps the children and their devices in a file                                    |
| `DeciderFile.cs`          | Keeps what the decider has to remember about each account in a file               |
| `Decisions.cs`            | Decides for one account, from the rules and the last report                       |
| `DecisionText.cs`         | Says in words what the PC does, or would do                                       |
| `ParentStates.cs`         | Makes the message to the parent's app                                             |
| `ParentActions.cs`        | How much extra time, and how much longer for the last known rules                 |
| `ParentControl.cs`        | What the window for changes does                                                  |
| `TimeInput.cs`            | Understands an amount of time, such as `1h 30m`                                   |
| `InstalledReader.cs`      | Works with the installed reader, and signs in for it                              |
| `ReaderAccount.cs`        | The steps to create and to remove the Windows user of the reader                  |
| `WindowsReaderUser.cs`    | What Windows does for them: the user, its folder, the task, the event log         |
| `WindowsReaderService.cs` | Starts and stops the service, and opens the window to sign in                     |
| `WindowsAccounts.cs`      | Lists the accounts of the PC                                                      |
| `SessionUser.cs`          | Finds who is at the PC                                                            |
