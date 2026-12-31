using System.Diagnostics;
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

  private static Task<string> Events() => RunWindows("wevtutil.exe", "qe", "Application", "/q:*[System[Provider[@Name='FamilyLinkWindows']]]", "/f:text");

  private static async Task WaitForEvent(string text)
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

  // One test, as only one installation can exist at a time.
  [Fact(Skip = "Only on GitHub.", SkipUnless = nameof(Enabled))]
  public async Task ItInstallsUpdatesAndRemovesItself()
  {
    try
    {
      Assert.StartsWith("0", await RunWindows("net.exe", "user", ReaderAccount.UserName, ReaderAccount.NewPassword()[..12] + "a!", "/add"), StringComparison.Ordinal);
      await Run("that this program has not created", 1, "--install");
      Assert.False(_user.Find()!.IsOurs);
      Assert.StartsWith("0", await RunWindows("net.exe", "user", ReaderAccount.UserName, "/delete"), StringComparison.Ordinal);

      await Run("'--other' is not known", 1, "--install", "--other");
      Assert.Null(_user.Find());

      var start = DateTimeOffset.UtcNow;
      await Run("use --setup", 0, "--install");
      var user = _user.Find()!;
      Assert.True(user.IsOurs);
      Assert.False(user.IsAdministrator);
      Assert.DoesNotContain(new WindowsAccounts().List(), a => a.Id == user.Id);
      Assert.True(IsHidden());
      Assert.Equal(ReadProblem.SignedOut, (await WaitForRead(start)).General!.Problem);
      await WaitForEvent("Nobody has signed in");
      await WaitForEvent("The decider has started");
      Assert.True(HasNotifications());
      Assert.All(Apps, a => Assert.True(File.Exists(a)));
      await Run("FamilyLinkWindows.decider is installed: running.", 0, "--status");
      // Whoever installs it gets the parent's app, but nobody has to be at a machine of GitHub.
      var parent = SessionUser.Find();
      TestContext.Current.TestOutputHelper?.WriteLine($"Somebody is at the PC: {parent is not null}");
      Assert.Equal(parent is null ? null : [parent], Settings.Load(SettingsFile).Parents);
      await WaitForParentApp(runs: parent is not null);

      // Nobody has this account, so nobody is locked, but the decider has to look at every session.
      await Run("FamilyLinkWindows.reader", 0, "--stop");
      start = DateTimeOffset.UtcNow;
      var assignment = new Assignment(new("S-1-5-21-1-1-1-1001", "test-account"), new("c", "test-child"), new("d", "test-device")) { Enabled = true };
      new Settings { TimeZone = "Europe/Zagreb", Assignments = [assignment], Parents = parent is null ? null : [parent] }.Save(SettingsFile);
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
      await WaitForEvent("The screen time rules are enabled for test-account.");
      await WaitForEvent("test-account: locked by a parent");
      // An update ends the app, as its files could not be replaced, and it comes back.
      await WaitForParentApp(runs: parent is not null);
      // A failure would show up at the first look at the sessions, right after that.
      await Task.Delay(2000, TestContext.Current.CancellationToken);
      Assert.DoesNotContain("cannot be listed", await Events(), StringComparison.Ordinal);
      Assert.DoesNotContain("cannot be found out", await Events(), StringComparison.Ordinal);
      Assert.DoesNotContain("test-child", await Events(), StringComparison.Ordinal);
      Assert.DoesNotContain("test-device", await Events(), StringComparison.Ordinal);
      await WaitForRead(start);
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
