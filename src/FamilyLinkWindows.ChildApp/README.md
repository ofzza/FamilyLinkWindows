# FamilyLinkWindows.ChildApp

The child's app: an icon next to the clock of Windows that says how long the PC can be used, with a small window and notifications before a lock. The [decider](../FamilyLinkWindows/README.md) starts it in the session of the child, with the child's rights, and starts it again when it ends. It is not meant to be started by hand.

It decides nothing. If it does not run, the only thing missing is the warnings. What it says, and when, is in [`FamilyLinkWindows.Messages`](../FamilyLinkWindows.Messages/README.md).

| Started with    |                                                                                                    |
| --------------- | -------------------------------------------------------------------------------------------------- |
| `--pipe <name>` | Shows what arrives through this named pipe, and ends with it                                       |
| `--mute`        | Mutes every sound output that is connected, and ends. The decider uses this right before a lock    |
| `--check`       | Creates the icon, the window and a notification without showing them, and ends. Only for the tests |

- **Notifications** are always the kind that Windows calls urgent, as it hides all others during a full-screen program. Windows asks once in each account whether to allow them. The app shows a first one when it starts in an account for the first time, so that a parent can answer. It notes that in the registry of the account, in `HKEY_CURRENT_USER\Software\FamilyLinkWindows`.
- **Windows only shows them for a registered name**, which `--install` adds to the registry.
- **It uses WPF** with the Fluent theme of Windows, and Windows Forms only for the icon. It needs the .NET Desktop Runtime.
- **It also builds on Linux,** but only runs on Windows.

## Layout

| File                                      |                                                               |
| ----------------------------------------- | ------------------------------------------------------------- |
| `Program.cs`                              | Decides between the three ways to start it                    |
| `App.cs`                                  | Reads what the decider sends, and keeps everything up to date |
| `StateWindow.xaml`, `StateWindow.xaml.cs` | The window                                                    |
| `TrayIcon.cs`                             | The icon next to the clock                                    |
| `Notifications.cs`                        | Shows notifications of Windows                                |
| `Sound.cs`                                | Mutes the PC                                                  |
