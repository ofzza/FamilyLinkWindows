# Installer

A program with windows that installs, updates and removes [FamilyLinkWindows](../src/FamilyLinkWindows/README.md) without a terminal. It is made with [Inno Setup](https://jrsoftware.org/isinfo.php), and only runs `--install` and `--uninstall` of the program, so there is one way to install.

```powershell
.\build.ps1    # makes out\FamilyLinkWindows-<version>-installer.exe, and -win-x64.zip
```

That works on Windows with the .NET SDK, and needs the internet for the first time. The script publishes the program for 64-bit Windows, and makes the installer and a zip from the same files. It gets the official Inno Setup from GitHub, checks it against a fixed checksum, and unpacks it into `.tools/`. Nothing is installed for that. The version comes from `Directory.Build.props`.

## What it does

- **Installing** unpacks the program into a temporary folder that only administrators can change, and runs `--install` there. When the .NET Desktop Runtime is missing, it gets the newest version of .NET 10 from Microsoft first. When something fails, it shows what the program has said, and leaves nothing of its own on the PC.
- **"Set it up now"** on the last page opens the parent's app at the Google sign-in. It is only offered when the program was not installed before, as an update keeps the sign-in.
- **Updating** is the same with a newer installer. Everything that is set up stays.
- **Its own files** are only the uninstaller, in `C:\Program Files\FamilyLinkWindows Installer`. They cannot be in the folder of the program, as each update replaces that as a whole.
- **Removing**, under "Installed apps" in Windows, asks whether to delete the settings too, and runs `--uninstall` from a copy, as the program could not delete its own files otherwise. When that fails, the entry stays, so that it can be tried again. It offers to restart Windows when the user of the reader can only be deleted then.
- **In a terminal**, `--uninstall` removes the entry and the uninstaller too, and `--install` gives the entry the version of the program. For both, [`InstallerEntry.cs`](../src/FamilyLinkWindows/InstallerEntry.cs) has the same names as the script. The installer sets the variable `FAMILYLINKWINDOWS_INSTALLER`, so that the program leaves them alone then.
- **Without windows**, with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`, it asks nothing and keeps the settings when it removes the program. The exit code is 0 when it worked. `/LOG=<file>` writes down everything, with what the program has said.
- **It is not signed**, so Windows warns about an unknown publisher.
- **It refuses** Windows on ARM and versions before Windows 10 2004, as nobody has tried them.

An older installer replaces a newer version without a question, as `--install` does. The older one may then refuse the settings.

| File                    |                                                                         |
| ----------------------- | ----------------------------------------------------------------------- |
| `build.ps1`             | Gets Inno Setup, publishes the program, makes the installer and the zip |
| `FamilyLinkWindows.iss` | The installer: its texts, and what it does                              |

Its test is `TheInstaller_InstallsUpdatesAndRemovesIt` in [`FamilyLinkWindows.Tests`](../tests/FamilyLinkWindows.Tests/README.md), which only runs on GitHub. [Making a release](../CONTRIBUTE.md#making-a-release) says how both files get there.
