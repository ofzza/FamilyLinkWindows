# FamilyLink.Reader

Reads the time limits of supervised children from Google Family Link, and turns them into the rules of [`FamilyLink.Core`](../FamilyLink.Core/README.md). It never changes anything in Family Link.

```csharp
await using var reader = new FamilyLinkReader(Browser.Find(BrowserKind.Edge)!, profileDirectory);
await reader.SignInAsync(startOver: false); // opens a window, and waits until the parent has closed it
foreach (var child in await reader.ListChildrenAsync())
{
  var rules = await reader.ReadRulesAsync(child.Id, DateTimeOffset.Now, TimeZoneInfo.Local); // by the id of the device
}
```

A program that has to open the window as another Windows user gets the browser and its arguments from `FamilyLinkReader.SignInWindow`, and starts it itself.

`profileDirectory` holds the parent's Google session. Whoever can read it could use that session, so it has to be in a protected place. No cookie or token ever leaves the browser.

| File                     |                                                                                 |
| ------------------------ | ------------------------------------------------------------------------------- |
| `IFamilyLinkReader.cs`   | What it offers, as an interface so that programs can be tested without Google   |
| `FamilyLinkReader.cs`    | Runs the hidden browser through Playwright, and opens the window to sign in     |
| `FamilyLinkException.cs` | Why something could not be read, which decides what a parent can do about it    |
| `Browser.cs`             | Finds Edge or Chrome                                                            |
| `ask.js`                 | Runs inside the Family Link page, and sends the requests                        |
| `Family.cs`              | Understands the answers about children and devices                              |
| `TimeLimits.cs`          | Understands the answers about time limits                                       |
| `AnswerPart.cs`          | A part of an answer that knows its place, for reporting what is not as expected |

## How it reads

The page of Family Link is loaded for every read, as this also renews the session. A script inside it then asks the same private interface that the page itself uses, `kidsmanagement-pa.clients6.google.com`, with `GET` requests only:

| Request                            | Used for                                                    |
| ---------------------------------- | ----------------------------------------------------------- |
| `families/mine/members`            | The supervised children                                     |
| `people/{child}/appsandusage`      | The names of their devices                                  |
| `people/{child}/timeLimit`         | The weekly rules, and changes for one day                   |
| `people/{child}/appliedTimeLimits` | What a parent did to each device, and its daily limit today |

## What the answers mean

Google documents none of this. It follows the analysis of [HAFamilyLink](https://github.com/noiwid/HAFamilyLink) (MIT), and what was seen on a real account. Both answers about time limits are lists without names. On is `2` and off is `1`, Monday is `1` and Sunday is `7`, and moments are milliseconds since 1970, sent as text. Hours are `[hour, minute]` without zeros at the end, so midnight is `[]`.

`timeLimit`:

| Place       |                                                                                                                                                                                                                                      |
| ----------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `[1][0][1]` | The hours of bedtime and school time: `[key, weekday, on, start, end, created, changed, switch]`                                                                                                                                     |
| `[1][1][0]` | Daily limits: `[on, when the day starts, [[key, weekday, on, minutes, ...], ...]]`                                                                                                                                                   |
| `[1][2]`    | Changes: `[id, created, type, ...]`. In type 9, one item holds `[on, start, end, key]` or `[on, start, end, null, [weekday, switch]]`. Type 8 has `[on, minutes, key of the weekly limit]` in `[11]`, and the device among its texts |
| `[1][5]`    | The switches: `[switch, 1 for bedtime or 2 for school time, on, [time]]`                                                                                                                                                             |

`appliedTimeLimits` has a list for each device in `[1]`:

| Place          |                                                                                    |
| -------------- | ---------------------------------------------------------------------------------- |
| `[0]`          | What a parent last did: `[id, created, type, device, ...]`                         |
| `[1]` to `[9]` | Among them, the daily limit today: `[key, weekday, on, minutes, created, changed]` |
| `[25]`         | The device                                                                         |

| Type      |                                                                                                |
| --------- | ---------------------------------------------------------------------------------------------- |
| `1`, `7`  | Lock, and lock except for the apps that are always allowed                                     |
| `3`, `4`  | Unlock. The app sends `3` during bedtime                                                       |
| `6`, `10` | Bonus time: milliseconds in `[10][0]` for Chromebooks, and seconds in `[13][0][0]` for Android |
| `8`       | Another daily limit for today, or none when it is off                                          |
| `9`       | A change to bedtime or school time for one day                                                 |

- **Bedtime and school time keep their hours when they are switched off.** Only a change for that day, or else the switch, says whether they apply.
- **Changes add up.** The newest one for a day counts. Last night's still matter in the morning, as bedtime runs past midnight.
- **A daily limit for today only** also applies when the weekly ones are off. The day begins at the hour in `[1][1][0][1]` of `timeLimit`, such as 06:00. The device names today's limit too, but can keep the last one after the limits are switched off. So the changes and the weekly limits count, and a new limit that only the device names is not understood.

## When an answer is not understood

Google can change all of this at any time. Everything that the rules depend on is checked, and the first thing that is not as expected ends the reading with `ReadProblem.NotUnderstood`. A rule that is quietly left out would look as if there were none. The message names the place, such as `timeLimit[1][0][1][3][7]`, but never what was there, so it can be shared.
