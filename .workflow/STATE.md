# Session state

## Next session: start here

Implementation stage. We plan, implement and test one part at a time. Parts 1 and 2, the spikes on the hidden browser and on locking, are done. So is part 3, the reusable service, in its own repository, `../DotNetSelfManagedService`. The library is finished, except for publishing it, which waits until this application is almost done. Step 4.1 (reading and dry run by hand) is done. Step 4.2 (saved rules and the grace period) is done. Step 4.3 (the reader as a service) is done. Its installation test passes on GitHub. Step 4.4 (the decider) is done. Its installation test passes on GitHub. Step 4.5 (the other accounts for the browser) is deferred, see the known open issues in the plan. Step 5.1 (locking) is done. Its installation test passes on GitHub. Step 5.2 (the child's app) is done, and so is part 5. Its installation test passes on GitHub. Next is part 7 (time on the PC and the daily limit), before part 6. Its questions are answered, its spike is done, and the plan for step 7.1 is written. It is done, and its installation test passes on GitHub. Step 7.2 (pausing the count when nobody is there) is done, and so is part 7. Its installation test passes on GitHub. Part 8 (ask a parent, with a PIN) is dropped. Next is part 6 (the parent's app), and first step 6.1, more time, and disabling and enabling the rules, in `--setup`. Step 6.1 is done. Its installation test passes on GitHub. Step 6.2 (what the child sees) is done, and its installation test passes on GitHub. It was tried together with step 6.3. Step 6.3 (the parent's app) is done, and so is part 6. Its installation test passes on GitHub. With that, all parts of the plan are done or dropped, except for the known open issues. Next is a new part 9, releases: first an installer with a window (Inno Setup, which runs `--install`), then a workflow that makes the program for x64 and the installer for each release on GitHub. The questions about it are answered, and the plan for step 9.1 (the installer) is approved. Step 9.1 is done, and the parent has tried everything in the virtual machine. Its installation test passes on GitHub. Step 9.2 (the workflow for releases) is built, and its tests pass on Linux and Windows. The workflow itself has never run, as only a tag starts it. Every version is released from `master`, also before 1.0. The tag `v0.1.0` is set there, which makes a draft of the release. Next steps: the parent tries the draft in the virtual machine, and publishes it.

## Open questions

None.

## Waiting on me

- Trying the draft of `v0.1.0` in the virtual machine, and publishing it on GitHub.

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
