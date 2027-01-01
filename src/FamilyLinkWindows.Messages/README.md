# FamilyLinkWindows.Messages

What the decider tells the [child's app](../FamilyLinkWindows.ChildApp/README.md) and the [parent's app](../FamilyLinkWindows.ParentApp/README.md), what the child's app answers, and what both say from that. All three programs use it. It needs no Windows, so everything in it is tested on every system.

- **`ChildState`** is the only message to the child's app: whether the PC can be used, when it locks and why, how much time is left today, when bonus time and extra time end, and since when the rules cannot be read. It is one line of JSON. It holds no names or ids of children, devices or accounts, and all times are in the time zone of the rules.
- **`Warnings`** decides when a notification is due. Unless the settings say otherwise, the child is warned 15, 5 and 1 minutes before a lock. Whoever signs in later than that is told at once, and when there is more time or less, it starts over. With a daily limit, the end also moves whenever nobody uses the PC. That is not worth another warning. While the rules cannot be read, the child is asked to get a parent after 30 minutes, and then every hour.
- **`Presence`** decides from the signs that the app finds whether somebody is at the PC. The app reports that with one of two characters.
- **`Texts`** holds everything that the child can read, in English. The time left and the end come first, as that is all that matters to the child. Parts of it, such as the daily limit, are only in the details, as two amounts of time next to each other look like a contradiction. Another language would be added there.
- **`ParentState`** is the only message to the parent's app: for each account its name, whom it follows, if anybody, whether the rules are enabled and all known, and the `ChildState`, and also whether Family Link is used, when it was read last and what is wrong. It names children and devices, so it only goes to accounts that a parent has chosen. Nothing comes back from that app.
- **`ParentNotices`** decides when a parent is told that they are needed: once each time, and only after 3 minutes, as a short problem goes away by itself.
- **`ParentTexts`** holds what the parent reads about the state.

## Layout

| File                                    |                                              |
| --------------------------------------- | -------------------------------------------- |
| `ChildState.cs`                         | The message, and the reasons for a lock      |
| `WarningTimes.cs`                       | The times for that, from the settings        |
| `Warnings.cs`                           | When which notification is due               |
| `Presence.cs`                           | Whether somebody is at the PC                |
| `Texts.cs`                              | All texts of the child's app                 |
| `ChildAppNames.cs`, `ParentAppNames.cs` | The names that the programs have to agree on |
| `IAppState.cs`                          | What both messages have in common            |
| `ParentState.cs`                        | The message to the parent's app              |
| `ParentNotices.cs`                      | When a parent is told that they are needed   |
| `ParentTexts.cs`                        | What the parent reads about the state        |
