using System.Runtime.Versioning;
using FamilyLink.Reader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using Ofzza.SelfManagedService;

namespace FamilyLinkWindows;

/// <summary>Puts the program together: as a service it is the reader, and by hand the dry run.</summary>
[SupportedOSPlatform("windows")]
internal static class ProgramSetup
{
  public static Task<int> RunAsync(string[] args)
  {
    var account = new ReaderAccount(new WindowsReaderUser());
    var questions = new SetupQuestions(account, Console.IsInputRedirected ? null : Console.In);
    return ServiceProgram.RunAsync(args, Define((builder, service) => Configure(builder, service, args)) with
    {
      ArgumentsHelp = """
          --setup    Sign in to Google, and choose which child and device this PC follows

        Without an argument, it reads the rules and shows what the PC would do. It locks nothing.
        Once it is installed, --setup is for the installed program, and needs administrator rights.
        """,
      BeforeInstall = setup => Task.FromResult(SetupQuestions.BeforeInstall(setup)),
      AfterInstall = setup =>
      {
        if (setup.InstalledBefore.Count == 0)
        {
          setup.Output.WriteLine("Nothing is restricted yet. Next, use --setup in a terminal with administrator rights.");
        }
        return Task.CompletedTask;
      },
      BeforeUninstall = setup => Task.FromResult(questions.BeforeUninstall(setup)),
      AfterUninstall = setup =>
      {
        // Otherwise it was done together with the service.
        if (setup.InstalledBefore.Count == 0)
        {
          account.Remove(setup.WorkingDirectory, setup.Output);
        }
        return Task.CompletedTask;
      },
    });
  }

  /// <summary>
  /// The program with its services. More than one from the start, as an installed program with a single service could not be
  /// updated to one with several.
  /// </summary>
  public static ProgramDefinition Define(Action<HostApplicationBuilder, ServiceContext> configure, bool runsNextToService = false)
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
          Name = "reader",
          Description = "Reads the screen-time rules from Family Link, through a hidden browser with few rights.",
          Account = ServiceAccount.Custom(
            install => Task.FromResult<AccountCredentials?>(account.Prepare(install.WorkingDirectory, install.Output)),
            removed =>
            {
              account.Remove(removed.WorkingDirectory, removed.Output);
              return Task.CompletedTask;
            }),
          AllowRunningNextToService = runsNextToService,
          Configure = configure,
        },
      ],
    };
  }

  private static void Configure(HostApplicationBuilder builder, ServiceContext service, IReadOnlyList<string> args)
  {
    if (WindowsServiceHelpers.IsWindowsService())
    {
      AddReader(builder, service);
      return;
    }
    // The library has already checked --service, which means the same as nothing while there is only one.
    if (args.Count > 0 && !(args is [var flag, _] && flag.TrimStart('-', '/').Equals("service", StringComparison.OrdinalIgnoreCase)))
    {
      throw new InvalidOperationException($"'{args[0]}' is not known here. See --help.");
    }
    AddDryRun(builder);
  }

  private static void AddReader(HostApplicationBuilder builder, ServiceContext service)
  {
    builder.Services.Configure<EventLogSettings>(settings => settings.SourceName = "FamilyLinkWindows");
    // Otherwise only warnings get there, and nobody would see that it works again.
    builder.Logging.AddFilter<EventLogLoggerProvider>("FamilyLinkWindows", LogLevel.Information);
    builder.Services.AddHostedService(services => new ReaderService(service, services.GetRequiredService<ILogger<ReaderService>>()));
  }

  private static void AddDryRun(HostApplicationBuilder builder)
  {
    // Other copies of the program are kept out until this one ends.
    var data = DataDirectory.Open(DataDirectory.ByHand);
    builder.Services.AddSingleton(_ => data);
    var settings = Settings.Load(data.SettingsFile);
    if (settings.Assignments.Count == 0)
    {
      throw new InvalidOperationException("no Windows account is set up yet. Use --setup.");
    }
    var timeZone = settings.FindTimeZone() ?? throw new InvalidOperationException("the time zone is not set yet. Use --setup.");
    if (!timeZone.HasSameRules(TimeZoneInfo.Local))
    {
      Console.WriteLine($"Windows uses another time zone now. The rules still apply in {timeZone.DisplayName}, which --setup can change.");
    }
    // Only what the dry run says matters here, not how the host is doing.
    builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
    var reader = CreateReader(settings, data);
    // Only what the host creates itself is closed at the end, and the hidden browser has to be.
    builder.Services.AddSingleton<IFamilyLinkReader>(_ => reader);
    builder.Services.AddSingleton(services => new DryRun(settings, services.GetRequiredService<IFamilyLinkReader>(), timeZone, Console.Out, new LastRules(data.LastRulesFile)));
    builder.Services.AddHostedService<DryRunService>();
  }

  /// <exception cref="SettingsException">The browser is not installed.</exception>
  public static FamilyLinkReader CreateReader(Settings settings, DataDirectory data) =>
    new(Browser.Find(settings.Browser) ?? throw new SettingsException($"{settings.Browser} is not installed. The settings in {data.SettingsFile} can name another browser."),
      data.BrowserProfile(settings.Browser));

  private sealed class DryRunService(DryRun dryRun) : BackgroundService
  {
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => dryRun.RunAsync(TimeProvider.System, stoppingToken);
  }

  /// <summary>Runs the reader. Settings that cannot be used are tried again, as the parent may correct them.</summary>
  private sealed class ReaderService(ServiceContext service, ILogger<ReaderService> log) : BackgroundService
  {
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
      log.LogInformation("The reader has started.");
      using var data = DataDirectory.Open(service.WorkingDirectory, service.SharedDirectory);
      string? reported = null;
      while (true)
      {
        try
        {
          var settings = Settings.Load(data.SettingsFile);
          await using var reader = CreateReader(settings, data);
          await new ReaderLoop(settings, reader, new(data.LastRulesFile), new(data.FamilyFile), log).RunAsync(TimeProvider.System, stoppingToken);
        }
        catch (SettingsException e)
        {
          if (reported != e.Message)
          {
            log.LogError("{Problem}", e.Message);
          }
          reported = e.Message;
        }
        await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
      }
    }
  }
}
