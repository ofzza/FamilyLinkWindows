# Plan

**Status:** the outline and part 1 were approved on 2026-12-25.

## How we work

One part at a time: plan it, implement it, test it on Windows, then decide what comes next. Only the next part is planned in detail. Tests that install a service, add a user or lock a session run in a throwaway virtual machine, never on the parent's own PC. They are run by hand, with scripts that do as much as possible. Everything else is tested automatically in the repository.

Each part tests an assumption or gives something usable, and the riskiest assumptions come first. After each part, the outline below is revised.

## Outline

| #   | Part                                                                                                                   | What it proves or gives                                                      | State    |
| --- | ---------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------- | -------- |
| 1   | [Spike: hidden browser in a service](#part-1-spike-hidden-browser-in-a-service)                                        | The design works at all                                                      | Approved |
| 2   | Lock from a service: lock a chosen account's session, lock it again after a sign-in, start a program in its session    | The PC can be controlled as specified                                        | Outline  |
| 3   | `DotNetSelfManagedService`: service or command line, install, uninstall, start, stop, restart, status                  | A reusable base for the service                                              | Outline  |
| 4   | Service in dry run: configurable account, child and device, read rules, saved for offline use, log of what it would do | First real version, safe to leave running                                    | Outline  |
| 5   | Locking for the parent's locks, downtime and school time, with warnings, the grace period and the child's app          | First usable version                                                         | Outline  |
| 6   | Parent's app: state, settings, Google sign-in, extending the grace period                                              | Settings without editing files                                               | Outline  |
| 7   | Time on the PC, daily limit and bonus time                                                                             | The daily limit works                                                        | Outline  |
| 8   | Ask a parent, with a PIN                                                                                               | A parent can grant time and extend the grace period from the child's session | Outline  |

Until part 6, settings are in a file, and the Google sign-in is started from the command line. Until part 8, only an administrator can extend the grace period, so locking stays off by default until then.

## Part 1: Spike: hidden browser in a service

**Goal:** find out whether a Windows service under its own limited account can read Family Link through a hidden browser, and keep the sign-in alive. Serves must-haves 2, 3 and 21 of the specification.

**Questions to answer**

1. Does Edge start hidden, in a service, under a limited account?
2. Can a parent sign in to Google in a visible window that uses that account's browser profile?
3. Can the service then read Family Link with that sign-in?
4. Does the sign-in survive more than 2 hours, a night, and a restart of the PC?
5. Is the profile unreadable for a standard Windows account?

**Account:** a separate local Windows user made for the service, "the service user" below. Rejected: the account Windows creates for each service, as showing the sign-in window as that account needs a fragile workaround.

**Where:** in a throwaway Windows 11 virtual machine, so that the parent's own PC gets no extra users or services. Recommended: Hyper-V, with a virtual TPM. Windows Sandbox would do for questions 1, 2, 3 and 5, but it loses everything when it is closed, which makes question 4 hard to test.

**Steps**

1. Build a small service in `./.workflow/.temp/spike-browser-service/`, reusing the reading code of the first probe. It reads every 5 minutes and logs only the time, the status and error details, never names, ids, usage or cookies.
2. Write three PowerShell scripts, to be read and then run by hand in an administrator window:
   - `install.ps1` creates the service user with a random password, copies the program to `Program Files`, creates a data folder that only the service user, administrators and Windows can open, and registers the service;
   - `sign-in.ps1` stops the service, sets a new random password, opens the visible browser as the service user, and starts the service again once the browser is closed;
   - `remove.ps1` removes everything the other two created, including the service user and its files.
3. The scripts never show or save a password. Windows itself keeps the service's password, as it does for every service that runs under a user account.
4. Run it for at least 24 hours, including a restart of the virtual machine.
5. Write the answers here, revise the outline, run `remove.ps1` and delete the folder.

**Changes to the virtual machine:** one local user, one service, one folder in `Program Files` and one in `ProgramData`. Installing is asked for separately, once the scripts can be read. The spike cannot lock anything.

**Works when** questions 1 to 5 are all answered with yes.

**If it does not work**

- The visible sign-in fails: try opening the window from a privileged service, into the parent's session.
- The browser does not run in a service: run it in the parent's or the child's session instead, which means going back to must-have 3.
- The sign-in does not last: go back to the specification, as must-have 21 would lock the PC too often.

**Documentation and tests:** none in the repository, as nothing in it changes. The results are recorded here.

**Open points**

- [x] The kind of account the service uses: a separate local user.
- [ ] Hyper-V virtual machine or Windows Sandbox.
- [ ] A new package, only for the spike: Microsoft's `Microsoft.Extensions.Hosting.WindowsServices`, to run as a service. Asked for separately.
- [ ] Pitfalls taken from the specification: "Browser in a background service", "Unknown life of the sign-in", "The sign-in is tied to the browser and the PC".

## Known open issues

None.
