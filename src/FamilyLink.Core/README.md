# FamilyLink.Core

Decides whether a device may be used at a given moment, why, and until when. It has no dependencies, does no I/O and never reads the clock, so every decision can be tested and made offline from stored rules.

| File                  |                                                                                                             |
| --------------------- | ----------------------------------------------------------------------------------------------------------- |
| `ScreenTimeRules.cs`  | The input: weekly schedules, changes for one date, limits, parent actions                                   |
| `ScreenTimePolicy.cs` | `ScreenTimePolicy.Evaluate`, which turns rules, usage and a time into an `AccessDecision`, and `DailyLimit` |

What decides, from strongest to weakest:

1. A parent's lock.
2. Bonus time that is still running.
3. A running bedtime or school time, unless a parent unlocked the device during it.
4. A daily limit that has been reached, unless a parent unlocked the device afterwards.

A schedule belongs to the day it starts on, and may run past midnight. The daily limit starts again at the reset time, which need not be midnight.
