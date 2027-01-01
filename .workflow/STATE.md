# Session state

## Next session: start here

Implementation stage. Parts 1 to 7 of the plan are done, and part 8 (ask a parent, with a PIN) is dropped. Part 9 (releases) is built: the installer and the workflow for releases work, and GitHub has a hidden draft of `v0.1.0`. Publishing waits for part 10.

Part 10 is rules set on the PC, with Family Link as an option. Step 10.1, the rules and `--setup`, is built. Next step: step 10.2, the parent's app. Its plan is approved, and building it comes next. The try in the virtual machine for both steps comes after that.

After that come limits for apps, websites and groups of them, which the specification describes under "Later". Publishing `DotNetSelfManagedService` to NuGet still waits until this application is almost done.

## Open questions

None.

## Waiting on me

- Trying the hidden draft of `v0.1.0` in the virtual machine, for the installer and for what Windows says about a downloaded one. It is not published: the first public version is the one in which Family Link is optional.
- Limits for apps and websites, later: five questions and the go-ahead for a spike, in `.workflow/.temp/app-limits/RESEARCH.md`. They can wait until rules can be set on the PC.

## Running

Nothing. The sign-in test on the parent's PC has ended, and the parent says that the sign-in lasted more than 24 hours. Weeks are still not tested. The parent has removed the test services from the virtual machine.

## History

- 2026-12-25: repository set up with the Default workflow.
- 2026-12-25: specification approved: "I approve the spec and I think we're ready for planning."
- 2026-12-25: outline and part 1 of the plan approved: "Approve and commit", with a separate local user for the service, and tests kept off the parent's own PC.
- 2026-12-25: part 2 of the plan approved: "Approve and commit".
- 2026-12-26: part 2 done, its results approved: "Approve and commit". The session is locked from outside.
- 2026-12-26: part 3 split into three steps, and step 3.1 approved: "Approve and commit".
- 2026-12-26: part 1 done, its results approved: "Approve and commit". The sign-in lasted a night and two restarts.
- 2026-12-26: step 3.1 done, and tested in the virtual machine.
- 2026-12-26: step 3.4 (instances) added to the plan, before step 3.2: "Approve and commit".
- 2026-12-26: step 3.4 done, and tested in the virtual machine.
- 2026-12-26: step 3.2 done, and tested in the virtual machine.
- 2026-12-26: must-have 3 revised, so that the parent chooses the browser's account, and part 3 split into five steps: "Approve and commit".
- 2026-12-26: step 3.3 (accounts) done, and tested in the virtual machine. It raised an open point for part 4: "Approve and commit".
- 2026-12-26: step 3.6 (help) added to the plan, before step 3.5: "Approve and commit".
- 2026-12-26: step 3.6 (help) done: "Approve and commit".
- 2026-12-26: step 3.5 (several services) done and tested in the virtual machine, which completes part 3: "Approve and commit".
- 2026-12-26: the project is renamed from WindowsFamilyLink to FamilyLinkWindows. The directory keeps its old name for now.
- 2026-12-26: first push of `master` and `develop` to GitHub: "Push both".
- 2026-12-27: plan for step 4.1 approved, with a warning instead of a refusal for a child's administrator account: "Approve everything else". Must-have 17 revised for `--purge`: "Approve".
- 2026-12-27: step 4.1 done, and tried in the virtual machine with a real account: "Approve and commit". The time zone will be saved by `--setup`, in step 4.2.
- 2026-12-27: plan for step 4.2 approved: "Approve and commit".
- 2026-12-27: step 4.2 done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-27: plan for step 4.3 approved, with the outline of 4.4: "Approve and commit". Must-have 17 revised, as a Google sign-in cannot outlive its Windows user: "Approve".
- 2026-12-27: step 4.3 done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-27: plan for step 4.4 approved: "Approve and commit". Must-have 21 revised, with 2 minutes for the reader after a start: "Approve".
- 2026-12-28: step 4.4 done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-28: must-have 9 revised, so that locking also mutes the sound: "Approve muting".
- 2026-12-28: part 5 split into two steps, and the plan for step 5.1 approved: "Approve and commit". Must-have 22 revised, so that the parent chooses how much time to add: "Let's just switch from hours to minutes (or not speficy just one unit) for better precision [...] Otherwise approved."
- 2026-12-28: step 5.1 done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-28: must-have 9 revised, so that only a foreseeable lock is announced: "Approve". WPF chosen for the child's app: "WPF with Fluent theme". Go-ahead for a spike: "Build it". It worked.
- 2026-12-28: plan for step 5.2 approved: "Approve and commit".
- 2026-12-28: step 5.2 done, and tried in the virtual machine with a real account, which completes part 5: "Approve and commit".
- 2026-12-28: step 4.5 deferred, and part 7 chosen before part 6: "Let's skip and plan on dropping 4.5, but don't completely forget about it yet".
- 2026-12-28: must-have 3 revised, so that only a user made for it runs the browser: "Approved". Go-ahead for the spike of part 7: "Go ahead."
- 2026-12-28: spike for part 7 done. It showed that a limit for today only is not read.
- 2026-12-28: plan for step 7.1 approved: "Approve and commit", with the used time in a file and not in the registry.
- 2026-12-30: step 7.1 done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-30: plan for step 7.2 approved: "Approve and commit", with game controllers as an idea for later.
- 2026-12-31: step 7.2 done, and tried in the virtual machine with a real account, which completes part 7: "Approve and commit".
- 2026-12-31: part 8 chosen before part 6: "Let's do (b) next".
- 2026-12-31: must-haves 19, 20 and 22 revised, so that there is no PIN, must-have 23 added, and part 8 dropped in favour of part 6: "I approve and want you to commit with a single note: Since the FamilyLink app can lock/unlock, let's not call the option in --setup lock/unlock [...] let's call it enable/disable instead."
- 2026-12-31: plan for step 6.1 approved: "Approve and commit". Must-have 10 revised, as the time is not counted while the rules are disabled.
- 2026-12-31: step 6.1 done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-31: plan for step 6.2 approved: "Approve", to be tried together with the parent's app: "let it be tested along side the next section".
- 2026-12-31: step 6.2 done, without a try by hand: "Looks great. One note: Under details, it would be better to show bonus time and extra time as 10mins, than until HH.mm". Changed like that before the commit.
- 2026-12-31: step 6.3 (the parent's app) planned as one step, with one approval for each opened window, and must-have 19 changed to that: "Approve and commit".
- 2026-12-31: step 6.3 done, and tried in the virtual machine with a real account, together with step 6.2, which completes part 6: "Approve and commit".
- 2026-12-31: part 9 (releases) chosen, and the installer before the release workflow: "Let's do the installer first, 'cos I will want the x86-64 .exe and the installer to be Releaes artifacts generated by the release workflow."
- 2026-12-31: must-haves 24 (installer) and 25 (releases on GitHub) added, and the plan for step 9.1 approved: "Approve and commit".
- 2026-12-31: step 9.1 (the installer) done, and tried in the virtual machine with a real account: "Approve and commit".
- 2026-12-31: the plan for step 9.2 (the workflow for releases) approved: "Approve and commit". Its questions: "(a) for all". The parent has switched on immutable releases on GitHub.
- 2026-12-31: step 9.2 (the workflow for releases) built, without a release yet: "Approve and commit".
- 2026-12-31: every version is released from `master`, also before 1.0, which changes `WORKFLOW.custom.md`: "Every release". Moving `master` and the tag `v0.1.0` approved: "Yes, with the tag".
- 2027-01-01: specification revised, so that Family Link is optional and rules can be set on the PC, and approved: "Approve and commit". Limits for apps and groups of apps are described under "Later". `v0.1.0` stays hidden: "(a)".
- 2027-01-01: the plan for part 10 (rules on the PC) approved, step 10.1 in detail and step 10.2 as an outline: "Approve and commit". Its questions: "Agreed with all recommendations, proceed". Must-have 5 asks now which hours to keep.
- 2027-01-01: step 10.1 done (rules on the PC, and the new `--setup`), with its seven decisions made while building: "Approve and commit". The try in the virtual machine follows after step 10.2.
- 2027-01-01: this directory moved to `/mnt/e/ofzza/FamilyLinkWindows`, next to `DotNetSelfManagedService`, by the user.
- 2027-01-01: the detailed plan for step 10.2 (the parent's app) approved: "Approve and commit". Its questions: "I approve of all recomendations". The fix of the installation test from step 10.1 approved: "Commit and push".
