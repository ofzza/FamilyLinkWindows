# FamilyLinkWindows.ParentApp

The parent's app: an icon next to the clock of Windows that says how much time each child has left, with a window for the state and another one for changes. The [decider](../FamilyLinkWindows/README.md) starts it in the session of each parent, with the parent's rights, and starts it again when it ends. It is not meant to be started by hand.

It has two halves, which are two processes:

- **Next to the clock**, it only shows what the decider sends. It has no special rights, and the connection only lets it read. The icon is orange when a parent is needed, and blue otherwise. A notification says so too, once when that begins, and once after each sign-in to Windows while it lasts. Short problems are not worth one, so it waits for 3 minutes.
- **The window for changes** opens with the buttons that carry a shield, after Windows has asked for approval. It stays approved until it is closed. It works on the files of the installed program, as `--setup` does, and saves every change at once. All of its decisions are in [`FamilyLinkWindows.Management`](../FamilyLinkWindows.Management/README.md).

| Started with                |                                                                                                                                                                                                   |
| --------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `--pipe <name>`             | Shows what arrives through this named pipe, and ends with it                                                                                                                                      |
| `--manage <page> [account]` | Opens the window for changes, at the page `children`, `settings` or `google`, and there at the account with this security identifier. Needs administrator rights                                  |
| `--check [folder]`          | Creates everything for an invented family without showing it, and ends. With a folder, it draws every window into a picture there, in both themes. Only for the tests, and to look at the windows |

- **Where the rules come from**, and what is set on the PC, can only be changed in `--setup` so far. Following a device asks the same question as there.
- **One window for changes** is enough for each session. While it is open, a click on the icon leads to it.
- **Whatever takes longer** runs next to the window, such as starting the reader again. Nothing else can be changed meanwhile. Closing the window during a sign-in ends the sign-in first, so that the reader runs again.
- **When nobody has the app any more**, the page for the children says so, and leads to where that is chosen. This happens when a parent installs the program from the account of a child, and then adds that account.
- **What a parent types stays**, although everything else is shown again every second. The fields are only filled again when the settings have changed.
- **It uses WPF** with the Fluent theme of Windows, and Windows Forms only for the icon. It needs the .NET Desktop Runtime. The icon and the notifications are the same code as in the [child's app](../FamilyLinkWindows.ChildApp/README.md).
- **It also builds on Linux,** but only runs on Windows.

## Layout

| File                                        |                                                                        |
| ------------------------------------------- | ---------------------------------------------------------------------- |
| `Program.cs`                                | Decides between the ways to start it                                   |
| `App.cs`                                    | Next to the clock: reads what the decider sends, and asks for approval |
| `StateWindow.xaml`, `StateWindow.xaml.cs`   | The window that only shows the state                                   |
| `AccountView.xaml`, `AccountView.xaml.cs`   | What applies to one account, in both windows                           |
| `ManageApp.cs`                              | Finds the installed program, and opens the window for changes          |
| `ManageWindow.xaml`, `ManageWindow.xaml.cs` | That window: its pages, and doing one thing at a time                  |
| `ChildrenPage.xaml`, `ChildrenPage.xaml.cs` | The page with the accounts, and adding one                             |
| `AccountCard.xaml`, `AccountCard.xaml.cs`   | Everything that can be changed about one account                       |
| `FollowForm.xaml`, `FollowForm.xaml.cs`     | Choosing a child and a device                                          |
| `SettingsPage.xaml`, `SettingsPage.xaml.cs` | The page with what applies to every account                            |
| `GooglePage.xaml`, `GooglePage.xaml.cs`     | The page with the sign-in and the browser                              |
| `Pages.cs`                                  | The names of the pages on the command line                             |
| `Look.cs`, `Styles.xaml`                    | What all windows have in common                                        |
| `Check.cs`                                  | Creates or draws every window with an invented family                  |
