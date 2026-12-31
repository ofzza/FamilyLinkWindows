using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Ofzza.SelfManagedService;

namespace FamilyLinkWindows;

/// <summary>What the library for services has to know about this program, and where it is installed.</summary>
[SupportedOSPlatform("windows")]
internal static class Installation
{
  public const string Reader = "reader";
  public const string Decider = "decider";

  /// <summary>
  /// The program with its services. The names of the program and of the services must not change between versions.
  /// </summary>
  /// <param name="configure">Adds the work of the service with this name.</param>
  /// <param name="runsNextToService">Whether it can run by hand while the services run.</param>
  public static ProgramDefinition Define(Action<string, HostApplicationBuilder, ServiceContext> configure, bool runsNextToService = false)
  {
    var account = new ReaderAccount(new WindowsReaderUser());
    return new()
    {
      Name = "FamilyLinkWindows",
      DisplayName = "Family Link for Windows",
      Description = "Applies a child's Family Link screen-time rules to this PC.",
      Services =
      [
        new()
        {
          Name = Reader,
          Description = "Reads the screen-time rules from Family Link, through a hidden browser with few rights.",
          Account = ServiceAccount.Custom(
            install => Task.FromResult<AccountCredentials?>(account.Prepare(install.WorkingDirectory, install.Output)),
            removed =>
            {
              account.Remove(removed.WorkingDirectory, removed.Output);
              return Task.CompletedTask;
            }),
          AllowRunningNextToService = runsNextToService,
          Configure = (builder, service) => configure(Reader, builder, service),
        },
        new()
        {
          Name = Decider,
          Description = "Locks Windows accounts when the rules say so, where a parent has enabled them.",
          // Only such a service can lock the session of another user.
          Account = ServiceAccount.FullRights,
          AllowRunningNextToService = runsNextToService,
          Configure = (builder, service) => configure(Decider, builder, service),
        },
      ],
    };
  }

  /// <summary>
  /// Only the library knows where they are, and it only tells a program that runs. So this runs one for a moment that does
  /// nothing.
  /// </summary>
  public static async Task<InstalledDirectories?> FindDirectoriesAsync()
  {
    InstalledDirectories? found = null;
    await ServiceProgram.RunAsync(["--service", Reader], Define((_, builder, service) =>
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
