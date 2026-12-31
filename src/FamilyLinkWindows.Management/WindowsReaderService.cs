using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.ServiceProcess;
using FamilyLink.Reader;

namespace FamilyLinkWindows;

/// <summary>Controls the real service of the reader.</summary>
/// <param name="browser">Finds the browser that the settings name now.</param>
/// <param name="data">Where the profile of the browser is.</param>
[SupportedOSPlatform("windows")]
internal sealed class WindowsReaderService(Func<BrowserKind> browser, DataDirectory data) : IReaderService
{
  public const string Name = "FamilyLinkWindows.reader";
  private const string DeciderName = "FamilyLinkWindows.decider";
  private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(90);

  public static bool IsInstalled => ServiceController.GetServices().Any(s => s.ServiceName.Equals(Name, StringComparison.OrdinalIgnoreCase));

  public bool IsRunning => Runs(Name);

  public bool IsDeciderRunning => Runs(DeciderName);

  private static bool Runs(string name) => ServiceController.GetServices().Any(s =>
    s.ServiceName.Equals(name, StringComparison.OrdinalIgnoreCase) && s.Status is (ServiceControllerStatus.Running or ServiceControllerStatus.StartPending));

  public void Start()
  {
    using var service = new ServiceController(Name);
    // Windows may have started it again by itself, after an error.
    if (service.Status is not (ServiceControllerStatus.Running or ServiceControllerStatus.StartPending))
    {
      service.Start();
    }
    service.WaitForStatus(ServiceControllerStatus.Running, LongestWait);
  }

  public void Stop()
  {
    using var service = new ServiceController(Name);
    if (service.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending))
    {
      service.Stop();
    }
    service.WaitForStatus(ServiceControllerStatus.Stopped, LongestWait);
  }

  public void SetPassword(string password)
  {
    using var service = new ServiceController(Name);
    if (!ChangeServiceConfigW(service.ServiceHandle, NoChange, NoChange, NoChange, null, null, 0, null, $@".\{ReaderAccount.UserName}", password, null))
    {
      throw new Win32Exception();
    }
  }

  public async Task SignInAsync(string password, CancellationToken cancellationToken)
  {
    var kind = browser();
    var path = Browser.Find(kind) ?? throw new InvalidOperationException($"{kind} is not installed.");
    var start = FamilyLinkReader.SignInWindow(path, data.BrowserProfile(kind));
    start.UserName = ReaderAccount.UserName;
    start.Domain = ".";
    start.PasswordInClearText = password;
    start.LoadUserProfile = true;
    // The user may not be able to open the current directory.
    start.WorkingDirectory = Environment.SystemDirectory;
    using var process = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("The browser did not start.");
    await process.WaitForExitAsync(cancellationToken);
  }

  private const uint NoChange = uint.MaxValue;

  [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
  private static extern bool ChangeServiceConfigW(
    SafeHandle service, uint type, uint start, uint errorControl, string? path, string? group, nint tag, string? dependencies, string? account, string? password, string? displayName);
}
