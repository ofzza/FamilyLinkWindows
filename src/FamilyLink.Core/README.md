# FamilyLink.Core

Decides whether a device may be used at a given moment, why, and until when. It has no dependencies, does no I/O and never reads the clock, so every decision can be tested and made offline from stored rules.

| File                  |                                                                                                                                 |
| --------------------- | ------------------------------------------------------------------------------------------------------------------------------- |
| `ScreenTimeRules.cs`  | The input: weekly schedules, changes for one date, limits, parent actions                                                       |
| `KnownRules.cs`       | The last known rules, how long they keep applying when they cannot be read, and extra time                                      |
| `ReaderWatch.cs`      | Notices when whoever reads the rules has stopped                                                                                |
| `ScreenTimePolicy.cs` | `ScreenTimePolicy.Evaluate`, which turns rules, usage and a time into an `AccessDecision`, and what is left of the `DailyLimit` |

`KnownRules.cs` adds rules that may be old: when they cannot be read, a grace period runs from the first failed read, and afterwards nothing is allowed until they can be read again. There are two lengths, for being offline and for when a parent has to do something. Once a parent is needed, going offline does not change that. A parent can keep the rules for longer, which delays the end. `ReaderWatch.cs` starts it at the last sign of life when nobody reads the rules any more.

What decides, from strongest to weakest:

1. A parent's lock that is newer than the extra time.
2. `ExtraTime` that is still running, which a parent gives on the PC and not in Family Link.
3. A grace period that has ended.
4. A parent's lock.
5. Bonus time that is still running.
6. A running bedtime or school time, unless a parent unlocked it during that.
7. A daily limit that has been reached, unless a parent unlocked it afterwards.

It does not matter to all of this whether a rule or a lock comes from Family Link or was set on the PC.

A schedule belongs to the day it starts on, and may run past midnight. The daily limit starts again at the reset time, which need not be midnight. For one date, there can be another limit than the weekly one, or none. How much time was used has to be counted by whoever asks.
