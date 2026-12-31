# FamilyLinkWindows.ChildApp

The child's app: an icon next to the clock of Windows that says how much time is left and until when, with a small window and notifications before a lock. The window has the same in large, and how the time comes about in details that are closed each time it opens. The [decider](../FamilyLinkWindows/README.md) starts it in the session of the child, with the child's rights, and starts it again when it ends. It is not meant to be started by hand.

It decides nothing. It reports whether somebody is at the PC, as the decider cannot see that from outside of the session. If it does not run, the warnings are missing, and the time on the PC counts all the time. What it says, and when, is in [`FamilyLinkWindows.Messages`](../FamilyLinkWindows.Messages/README.md).

| Started with    |                                                                                                                                                                                     |
| --------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `--pipe <name>` | Shows what arrives through this named pipe, reports there every 5 seconds whether somebody is at the PC, and ends with it. With `--welcome` after it, it shows a first notification |
| `--mute`        | Mutes every sound output that is connected, and ends. The decider uses this right before a lock                                                                                     |
| `--check`       | Creates the icon, the window and a notification without showing them, and ends. Only for the tests                                                                                  |

- **Notifications** are always the kind that Windows calls urgent, as it hides all others during a full-screen program. Windows asks once in each account whether to allow them. The app shows a first one when it starts in an account for the first time, so that a parent can answer. The decider remembers where that was, and starts the app with `--welcome` then.
- **Windows only shows them for a registered name**, which `--install` adds to the registry.
- **The icon** is blue, and orange from the first warning on or when a parent is needed. Both files come from [`assets/`](../../assets/), where a script makes them from `icon.svg`.
- **It uses WPF** with the Fluent theme of Windows, and Windows Forms only for the icon. It needs the .NET Desktop Runtime.
- **It also builds on Linux,** but only runs on Windows.

## Layout

| File                                      |                                                                |
| ----------------------------------------- | -------------------------------------------------------------- |
| `Program.cs`                              | Decides between the three ways to start it                     |
| `App.cs`                                  | Reads what the decider sends, and keeps everything up to date  |
| `StateWindow.xaml`, `StateWindow.xaml.cs` | The window                                                     |
| `TrayIcon.cs`                             | The icon next to the clock, also of the parent's app           |
| `Notifications.cs`                        | Shows notifications of Windows, also those of the parent's app |
| `Sound.cs`                                | Mutes the PC, and tells whether there is a sound               |
| `Signs.cs`                                | Finds signs of somebody at the PC: input, sound and media      |
