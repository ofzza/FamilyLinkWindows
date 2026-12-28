using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using FamilyLink.Reader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Ofzza.SelfManagedService;

namespace FamilyLinkWindows;

/// <summary>Runs <c>--setup</c>: for the installed reader when there is one, and otherwise for what runs by hand.</summary>
[SupportedOSPlatform("windows")]
internal static class SetupCommand
{
  public static async Task<int> RunAsync()
  {
    try
    {
      return await (WindowsReaderService.IsInstalled ? RunInstalledAsync() : RunByHandAsync()) ? 0 : 1;
    }
    catch (SettingsException e)
    {
      Console.Error.WriteLine(e.Message);
      return 1;
    }
  }

  private static async Task<bool> RunByHandAsync()
  {
    using var data = DataDirectory.Open(DataDirectory.ByHand);
    var settings = Settings.Load(data.SettingsFile);
    await using var reader = ProgramSetup.CreateReader(settings, data);
    return await AskAsync(settings, reader, s => s.Save(data.SettingsFile));
  }

  private static async Task<bool> RunInstalledAsync()
  {
    if (!Environment.IsPrivilegedProcess)
    {
      throw new SettingsException("The program is installed, so --setup needs administrator rights. Open a terminal as administrator and try again. Nothing was changed.");
    }
    var directories = await FindDirectoriesAsync()
      ?? throw new SettingsException("The directories of the installed program cannot be found. Use --install to create them again.");
    using var data = DataDirectory.OfReader(directories.WorkingDirectory, directories.SharedDirectory);
    var settings = Settings.Load(data.SettingsFile);
    // The file can also be changed by hand while --setup is open.
    var service = new WindowsReaderService(() => Settings.Load(data.SettingsFile).Browser, data);
    await using var reader = new InstalledReader(data, service, new WindowsReaderUser(), TimeProvider.System);
    Console.WriteLine("This sets up the installed program.");
    if (reader.EnsureRunning() is { } problem)
    {
      Console.WriteLine(problem);
    }
    return await AskAsync(settings, reader, reader.Save, reader);
  }

  private static async Task<bool> AskAsync(Settings settings, IFamilyLinkReader reader, Action<Settings> save, IInstalledProgram? installed = null)
  {
    // Windows shows nothing of what runs in session 0, which is also where SSH puts its commands.
    using var process = Process.GetCurrentProcess();
    using var user = WindowsIdentity.GetCurrent();
    var setup = new Setup(reader, new WindowsAccounts(), save, process.SessionId != 0,
      TimeProvider.System, TimeZoneInfo.Local, TimeZoneInfo.GetSystemTimeZones(), Console.In, Console.Out, installed, user.User?.Value);
    return await setup.RunAsync(settings, CancellationToken.None);
  }

  /// <summary>
  /// Only the library knows where they are, and it only tells a program that runs. So this runs one for a moment that does
  /// nothing.
  /// </summary>
  private static async Task<InstalledDirectories?> FindDirectoriesAsync()
  {
    InstalledDirectories? found = null;
    await ServiceProgram.RunAsync(["--service", "reader"], ProgramSetup.Define((_, builder, service) =>
    {
      found = service.Installed;
      builder.Logging.ClearProviders();
      builder.Services.AddHostedService<EndAtOnce>();
    }, runsNextToService: true));
    return found;
  }

  private sealed class EndAtOnce(IHostApplicationLifetime lifetime) : BackgroundService
  {
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
      lifetime.StopApplication();
      return Task.CompletedTask;
    }
  }
}
