using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.Versioning;
using FamilyLink.Core;
using FamilyLink.Reader;
using FamilyLinkWindows.Messages;
using Microsoft.Win32;

namespace FamilyLinkWindows.Tests;

/// <summary>
/// Installs the real program, with its Windows user and its service. Only on GitHub, whose machines are thrown away
/// afterwards. No test may do this on somebody's PC.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class RealInstallationTests
{
  private static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FamilyLinkWindows");
  private static readonly string Program = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FamilyLinkWindows");
  private static readonly string ParentApp = Path.Combine(Program, ParentAppNames.Folder, ParentAppNames.FileName);
  private static readonly string[] Apps = [Path.Combine(Program, ChildAppNames.Folder, ChildAppNames.FileName), ParentApp];
  private static readonly string SettingsFile = Path.Combine(Data, "shared", "settings.json");
  private static readonly string LastRulesFile = Path.Combine(Data, "main", "last-rules.json");
  private static readonly DeciderFile Decider = new(Path.Combine(Data, "main", "decider.json"));
  private readonly WindowsReaderUser _user = new();
  private readonly DateTime _start = DateTime.UtcNow;

  public static bool Enabled => OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";

  private static async Task Run(string expected, int code, params string[] arguments)
  {
    var (actual, output) = await ProgramTests.Run(arguments);
    TestContext.Current.TestOutputHelper?.WriteLine($"{string.Join(' ', arguments)}: {actual}\n{output}");
    Assert.Contains(expected, output, StringComparison.Ordinal);
    Assert.Equal(code, actual);
  }

  private static async Task<string> RunWindows(string program, params string[] arguments)
  {
    using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
    var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
    var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
    await process.WaitForExitAsync(TestContext.Current.CancellationToken);
    return process.ExitCode + (await output + await error);
  }

  private static async Task<RulesReport> WaitForRead(DateTimeOffset after)
  {
    for (var i = 0; i < 60; i++)
    {
      if (new LastRules(LastRulesFile).TryRead() is { } last && last.At > after)
      {
        return last;
      }
      await Task.Delay(1000, TestContext.Current.CancellationToken);
    }
    throw new TimeoutException("The reader has not reported.");
  }

  /// <summary>Waits until the parent's app runs, or does not. Without anybody at the PC, it never does.</summary>
  private static async Task WaitForParentApp(bool runs)
  {
    for (var i = 0; i < 60; i++)
    {
      var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ParentApp));
      Array.ForEach(processes, p => p.Dispose());
      if (processes.Length > 0 == runs)
      {
        return;
      }
      await Task.Delay(1000, TestContext.Current.CancellationToken);
    }
    throw new TimeoutException($"The parent's app {(runs ? "does not run" : "still runs")}.");
  }

  /// <summary>Only of this test, as the other one leaves its own in the log.</summary>
  private Task<string> Events() => RunWindows("wevtutil.exe", "qe", "Application",
    $"/q:*[System[Provider[@Name='FamilyLinkWindows'] and TimeCreated[@SystemTime>='{_start.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)}']]]", "/f:text");

  private async Task WaitForEvent(string text)
  {
    for (var i = 0; i < 60; i++)
    {
      if ((await Events()).Contains(text, StringComparison.Ordinal))
      {
        return;
      }
      await Task.Delay(1000, TestContext.Current.CancellationToken);
    }
    throw new TimeoutException($"The event log has no entry with '{text}'.");
  }

  /// <summary>
  /// Does something while there is a user of that name that this program has not created. After the other test, its own
  /// user can be there until a restart. Only the description says whose it is, so changing that is enough then.
  /// </summary>
  private async Task WithForeignUser(Func<Task> action)
  {
    var isLeft = _user.Find() is not null;
    await ChangeUser(isLeft ? ["/comment:Belongs to somebody else"] : [ReaderAccount.NewPassword()[..12] + "a!", "/add"]);
    Assert.False(_user.Find()!.IsOurs);
    await action();
    Assert.False(_user.Find()!.IsOurs);
    await ChangeUser(isLeft ? [$"/comment:{WindowsReaderUser.Mark}"] : ["/delete"]);
    Assert.Equal(isLeft, _user.Find()?.IsOurs ?? false);

    static async Task ChangeUser(string[] how) =>
      Assert.StartsWith("0", await RunWindows("net.exe", ["user", ReaderAccount.UserName, .. how]), StringComparison.Ordinal);
  }

  // One test, as only one installation can exist at a time. The one for the installer is in this class too, so they never
  // run at the same time. Either can be the first.
  [Fact(Skip = "Only on GitHub.", SkipUnless = nameof(Enabled))]
  public async Task ItInstallsUpdatesAndRemovesItself()
  {
    try
    {
      await WithForeignUser(() => Run("that this program has not created", 1, "--install"));

      var left = _user.Find();
      await Run("'--other' is not known", 1, "--install", "--other");
      Assert.Equal(left, _user.Find());

      var start = DateTimeOffset.UtcNow;
      await Run("use --setup", 0, "--install");
      var user = _user.Find()!;
      Assert.True(user.IsOurs);
      Assert.False(user.IsAdministrator);
      Assert.DoesNotContain(new WindowsAccounts().List(), a => a.Id == user.Id);
      Assert.True(IsHidden());
      // Nobody uses Family Link yet, so the reader must neither complain nor open a browser.
      Assert.Null((await WaitForRead(start)).General);
      await WaitForEvent("Family Link is not used");
      await WaitForEvent("The decider has started");
      Assert.DoesNotContain("Nobody has signed in", await Events(), StringComparison.Ordinal);
      Assert.True(HasNotifications());
      Assert.All(Apps, a => Assert.True(File.Exists(a)));
      await Run("FamilyLinkWindows.decider is installed: running.", 0, "--status");
      // Whoever installs it gets the parent's app, but nobody has to be at a machine of GitHub.
      var parent = SessionUser.Find();
      TestContext.Current.TestOutputHelper?.WriteLine($"Somebody is at the PC: {parent is not null}");
      Assert.Equal(parent is null ? null : [parent], Settings.Load(SettingsFile).Parents);
      await WaitForParentApp(runs: parent is not null);

      // Without Google, bedtime on the PC already locks. It is around now, whenever this runs. Nobody has this account, so
      // nobody is locked, but the decider has to look at every session.
      var account = new Assignment(new("S-1-5-21-1-1-1-1001", "test-account")) { Enabled = true };
      var zagreb = new Settings { TimeZone = "Europe/Zagreb" }.FindTimeZone()!;
      string Clock(int hours) => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow.AddHours(hours), zagreb).ToString("HH:mm", CultureInfo.InvariantCulture);
      Settings.Change(SettingsFile, s => s with { TimeZone = "Europe/Zagreb", Assignments = [account.WithOnPc(RuleKind.Bedtime, $"daily {Clock(-3)}-{Clock(3)}")] });
      await WaitForEvent("The screen time rules are enabled for test-account.");
      await WaitForEvent("test-account: locked: bedtime until");

      await Run("FamilyLinkWindows.reader", 0, "--stop");
      start = DateTimeOffset.UtcNow;
      var assignment = RuleChanges.Follow(account, new(new("c", "test-child"), new("d", "test-device")), usesEverything: true);
      new Settings { TimeZone = "Europe/Zagreb", UseFamilyLink = true, Assignments = [assignment], Parents = parent is null ? null : [parent] }.Save(SettingsFile);
      new LastRules(LastRulesFile).Save(
        new Dictionary<Assignment, KnownRules> { [assignment] = new(new() { Action = new ParentAction.Lock(start) }, start) },
        new(start, null, new Dictionary<Assignment, ReadFailure>()));
      var used = new AccountMemory("S-1-5-21-1-1-1-1002", new(2026, 12, 25), 1234, null, true);
      Decider.Save([used]);
      // An update leaves stopped services stopped.
      await Run("FamilyLinkWindows.reader", 0, "--start");
      await Run("Updated FamilyLinkWindows.decider", 0, "--install");
      Assert.Equal(user, _user.Find());
      Assert.True(HasNotifications());
      Assert.All(Apps, a => Assert.True(File.Exists(a)));
      await WaitForEvent("test-account: locked by a parent");
      await WaitForEvent("Nobody has signed in");
      // An update ends the app, as its files could not be replaced, and it comes back.
      await WaitForParentApp(runs: parent is not null);
      // A failure would show up at the first look at the sessions, right after that.
      await Task.Delay(2000, TestContext.Current.CancellationToken);
      Assert.DoesNotContain("cannot be listed", await Events(), StringComparison.Ordinal);
      Assert.DoesNotContain("cannot be found out", await Events(), StringComparison.Ordinal);
      Assert.DoesNotContain("test-child", await Events(), StringComparison.Ordinal);
      Assert.DoesNotContain("test-device", await Events(), StringComparison.Ordinal);
      // The account follows a device, so the problem is its own, and not a general one.
      Assert.Contains((await WaitForRead(start)).AllFailures, f => f.Problem == ReadProblem.SignedOut);
      // The used time survives an update. The decider saves it when it stops, with the accounts that it has decided for.
      await Run("FamilyLinkWindows.reader", 0, "--stop");
      Assert.Contains(used, Decider.Read());
      Assert.Contains(Decider.Read(), a => a.AccountId == assignment.Account.Id);

      await Run("The Google sign-in is deleted.", 0, "--uninstall");
      Assert.False(WindowsReaderService.IsInstalled);
      await WaitForParentApp(runs: false);
      Assert.False(HasNotifications());
      Assert.All(Apps, a => Assert.False(File.Exists(a)));
      await Run("FamilyLinkWindows.decider is not installed.", 0, "--status");
      Assert.False(Directory.Exists(Path.Combine(Data, "main")));
      Assert.True(File.Exists(SettingsFile));
      Assert.Null(Registry.LocalMachine.OpenSubKey(WindowsReaderUser.EventSource));
      await AssertUserIsGoneOrWaits();

      // Before a restart, the user can still be there, and must not be deleted at the next start any more.
      start = DateTimeOffset.UtcNow;
      await Run("use --setup", 0, "--install");
      Assert.True(_user.Find()!.IsOurs);
      Assert.False(await HasTask());
      await WaitForRead(start);

      await Run("The Google sign-in is deleted.", 0, "--uninstall", "--purge");
      Assert.False(Directory.Exists(Data));
      await AssertUserIsGoneOrWaits();
    }
    finally
    {
      await ProgramTests.Run("--uninstall", "--purge");
    }
  }

  /// <summary>
  /// The real installer, without its windows. It runs what the test above has tried, so this is about what it adds: the
  /// entry in Windows, its own files, and telling whether it worked.
  /// </summary>
  [Fact(Skip = "Only on GitHub.", SkipUnless = nameof(Enabled))]
  public async Task TheInstaller_InstallsUpdatesAndRemovesIt()
  {
    // Fails without it, as nobody would notice otherwise that this is never tested.
    var installer = Environment.GetEnvironmentVariable("FAMILYLINKWINDOWS_INSTALLER_FILE") ?? throw new InvalidOperationException("The workflow has to make the installer first.");
    try
    {
      await WithForeignUser(async () => Assert.Contains("that this program has not created", await RunInstaller(installer, works: false), StringComparison.Ordinal));
      Assert.Null(FindEntry());
      Assert.False(Directory.Exists(InstallerEntry.Folder));

      await RunInstaller(installer, works: true);
      Assert.True(WindowsReaderService.IsInstalled);
      Assert.All(Apps, a => Assert.True(File.Exists(a)));
      Assert.Equal(InstallerEntry.Version, FindEntry()?.Version);
      Assert.True(File.Exists(FindEntry()!.Value.Uninstaller));

      // An update keeps the settings. One that is done in a terminal also changes the version that Windows shows.
      Settings.Change(SettingsFile, s => s with { ReadEveryMinutes = 7 });
      await RunInstaller(installer, works: true);
      using (var key = Registry.LocalMachine.OpenSubKey(InstallerEntry.Key, writable: true)!)
      {
        key.SetValue("DisplayVersion", "0.0.1");
      }
      await Run("Updated FamilyLinkWindows.decider", 0, "--install");
      Assert.Equal(InstallerEntry.Version, FindEntry()?.Version);
      Assert.Equal(7, Settings.Load(SettingsFile).ReadEveryMinutes);

      string[] FindFilesInUse() => Directory.GetDirectories(Path.GetDirectoryName(Program)!, "FamilyLinkWindows~removed-*");
      var inUse = FindFilesInUse();
      await RunInstaller(FindEntry()!.Value.Uninstaller, works: true);
      Assert.False(WindowsReaderService.IsInstalled);
      Assert.Null(FindEntry());
      // Nothing of the program waits for a restart, as its uninstaller runs a copy.
      Assert.Equal(inUse, FindFilesInUse());
      Assert.False(Directory.Exists(Program));
      Assert.Equal(7, Settings.Load(SettingsFile).ReadEveryMinutes);
      await WaitUntilGone(InstallerEntry.Folder);

      await RunInstaller(installer, works: true);
      await Run("The Google sign-in is deleted.", 0, "--uninstall", "--purge");
      Assert.Null(FindEntry());
      Assert.False(Directory.Exists(InstallerEntry.Folder));
      Assert.False(Directory.Exists(Data));
    }
    finally
    {
      await ProgramTests.Run("--uninstall", "--purge");
    }
  }

  /// <summary>It has the same files as the installer, so this only looks whether they arrive, and changes nothing.</summary>
  [Fact(Skip = "Only on GitHub.", SkipUnless = nameof(Enabled))]
  public async Task TheZip_HasTheWholeProgram()
  {
    var made = Path.GetDirectoryName(Environment.GetEnvironmentVariable("FAMILYLINKWINDOWS_INSTALLER_FILE")!)!;
    var folder = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-");
    try
    {
      await ZipFile.ExtractToDirectoryAsync(Path.Combine(made, $"FamilyLinkWindows-{InstallerEntry.Version}-win-x64.zip"), folder.FullName, TestContext.Current.CancellationToken);
      Assert.Contains("FamilyLinkWindows.decider", await RunWindows(Path.Combine(folder.FullName, "FamilyLinkWindows.exe"), "--status"), StringComparison.Ordinal);
      string[] others = [Path.Combine(ChildAppNames.Folder, ChildAppNames.FileName), Path.Combine(ParentAppNames.Folder, ParentAppNames.FileName), @".playwright\node\win32_x64\node.exe", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt"];
      Assert.All(others, f => Assert.True(File.Exists(Path.Combine(folder.FullName, f)), f));
    }
    finally
    {
      folder.Delete(recursive: true);
    }
  }

  /// <returns>What it has written into its log, which has everything that the program has said.</returns>
  private static async Task<string> RunInstaller(string program, bool works)
  {
    var log = Path.Combine(Path.GetTempPath(), $"FamilyLinkWindowsTests-{Guid.NewGuid():N}.log");
    try
    {
      var result = await RunWindows(program, "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", $"/LOG={log}");
      var text = await ReadOnceClosed(log);
      TestContext.Current.TestOutputHelper?.WriteLine($"{Path.GetFileName(program)}: {result}\n{text}");
      Assert.Equal(works, result == "0");
      return text;
    }
    finally
    {
      File.Delete(log);
    }
  }

  /// <summary>The uninstaller goes on in a copy of itself, which still writes the log when the first one has ended.</summary>
  private static async Task<string> ReadOnceClosed(string log)
  {
    for (var i = 0; ; i++)
    {
      try
      {
        return await File.ReadAllTextAsync(log, TestContext.Current.CancellationToken);
      }
      catch (IOException) when (i < 20)
      {
        await Task.Delay(500, TestContext.Current.CancellationToken);
      }
    }
  }

  private static (string? Version, string Uninstaller)? FindEntry()
  {
    using var key = Registry.LocalMachine.OpenSubKey(InstallerEntry.Key);
    // It is a command, with the file in quotes and an argument after it.
    return key is null ? null : (key.GetValue("DisplayVersion") as string, ((string)key.GetValue("UninstallString")!).Split('"')[1]);
  }

  /// <summary>The uninstaller deletes itself last, when it has already ended.</summary>
  private static async Task WaitUntilGone(string folder)
  {
    for (var i = 0; i < 20 && Directory.Exists(folder); i++)
    {
      await Task.Delay(500, TestContext.Current.CancellationToken);
    }
    Assert.False(Directory.Exists(folder));
  }

  private static bool HasNotifications()
  {
    return AppSetup.Notifications.All(n =>
    {
      using var key = Registry.LocalMachine.OpenSubKey(n.Key);
      return key is not null;
    });
  }

  private static bool IsHidden()
  {
    using var key = Registry.LocalMachine.OpenSubKey(WindowsReaderUser.HiddenUsers);
    return key?.GetValue(ReaderAccount.UserName) is 0;
  }

  private static async Task<bool> HasTask() =>
    (await RunWindows("schtasks.exe", "/query", "/tn", WindowsReaderUser.TaskName)).StartsWith('0');

  private async Task AssertUserIsGoneOrWaits()
  {
    var isLeft = _user.Find() is not null;
    Assert.Equal(isLeft, await HasTask());
    // As long as the user is there, it stays off the sign-in screen.
    Assert.Equal(isLeft, IsHidden());
    Assert.True(!isLeft || WindowsAccounts.IsDisabled(ReaderAccount.UserName));
  }
}
