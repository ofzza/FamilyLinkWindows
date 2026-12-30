using System.Runtime.Versioning;
using FamilyLink.Reader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using Ofzza.SelfManagedService;

namespace FamilyLinkWindows;

/// <summary>Puts the program together from its two services, which work in the same way when they run by hand, except that nothing is locked then.</summary>
[SupportedOSPlatform("windows")]
internal static class ProgramSetup
{
  private const string Reader = "reader";
  private const string Decider = "decider";

  public static Task<int> RunAsync(string[] args)
  {
    var account = new ReaderAccount(new WindowsReaderUser());
    var questions = new SetupQuestions(account, Console.IsInputRedirected ? null : Console.In);
    return ServiceProgram.RunAsync(args, Define((name, builder, service) => Configure(name, builder, service, args)) with
    {
      ArgumentsHelp = """
          --setup    Sign in to Google, and choose which child and device this PC follows

        Without an argument, it reads the rules and shows what the PC would do. It locks nothing.
        Once it is installed, --setup is for the installed program, and needs administrator rights.
        """,
      BeforeInstall = setup => Task.FromResult(SetupQuestions.BeforeInstall(setup, ChildAppSetup.HasDesktopRuntime())),
      AfterInstall = setup =>
      {
        ChildAppSetup.AddNotifications();
        if (setup.InstalledBefore.Count == 0)
        {
          setup.Output.WriteLine("Nothing is restricted yet. Next, use --setup in a terminal with administrator rights.");
        }
        return Task.CompletedTask;
      },
      BeforeUninstall = setup => Task.FromResult(questions.BeforeUninstall(setup)),
      AfterUninstall = setup =>
      {
        ChildAppSetup.RemoveNotifications();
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
          Description = "Locks Windows accounts when the rules say so, where a parent has switched that on.",
          // Only such a service can lock the session of another user.
          Account = ServiceAccount.FullRights,
          AllowRunningNextToService = runsNextToService,
          Configure = (builder, service) => configure(Decider, builder, service),
        },
      ],
    };
  }

  private static void Configure(string name, HostApplicationBuilder builder, ServiceContext service, IReadOnlyList<string> args)
  {
    if (WindowsServiceHelpers.IsWindowsService())
    {
      builder.Services.Configure<EventLogSettings>(settings => settings.SourceName = "FamilyLinkWindows");
      // Otherwise only warnings get there, and nobody would see that it works again, or what is decided.
      builder.Logging.AddFilter<EventLogLoggerProvider>("FamilyLinkWindows", LogLevel.Information);
      builder.Services.AddSingleton<IHostedService>(services => name == Reader
        ? new ReaderService(() => DataDirectory.Open(service.WorkingDirectory, service.SharedDirectory), services.GetRequiredService<ILogger<ReaderService>>())
        : new DeciderService(DataDirectory.OfReader(service.WorkingDirectory, service.SharedDirectory), services.GetRequiredService<ILogger<DeciderService>>(), new WindowsSessions(), new WindowsChildPrograms()));
      return;
    }
    // The library has already checked --service.
    if (args.Count > 0 && !(args is [var flag, _] && flag.TrimStart('-', '/').Equals("service", StringComparison.OrdinalIgnoreCase)))
    {
      throw new InvalidOperationException($"'{args[0]}' is not known here. See --help.");
    }
    AddByHand(name, builder);
  }

  /// <summary>The same work in the directory of the user, but only once somebody has used <c>--setup</c>.</summary>
  private static void AddByHand(string name, HostApplicationBuilder builder)
  {
    var data = DataDirectory.OfReader(DataDirectory.ByHand, DataDirectory.ByHand);
    var settings = Settings.Load(data.SettingsFile);
    if (settings.Assignments.Count == 0)
    {
      throw new InvalidOperationException("no Windows account is set up yet. Use --setup.");
    }
    var timeZone = settings.FindTimeZone() ?? throw new InvalidOperationException("the time zone is not set yet. Use --setup.");
    // Only what the services say matters here, not how the host is doing.
    builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
    var log = new ConsoleLog(Console.Out, TimeProvider.System, timeZone);
    if (name == Reader)
    {
      if (!timeZone.HasSameRules(TimeZoneInfo.Local))
      {
        Console.WriteLine($"Windows uses another time zone now. The rules still apply in {timeZone.DisplayName}, which --setup can change.");
      }
      // Other copies of the program are kept out until this one ends, so this has to fail before anything starts.
      var own = DataDirectory.Open(DataDirectory.ByHand);
      builder.Services.AddHostedService(_ => new ReaderService(() => own, log));
    }
    else
    {
      builder.Services.AddHostedService(_ => new DeciderService(data, log));
    }
  }

  /// <exception cref="SettingsException">The browser is not installed.</exception>
  public static FamilyLinkReader CreateReader(Settings settings, DataDirectory data) =>
    new(Browser.Find(settings.Browser) ?? throw new SettingsException($"{settings.Browser} is not installed. The settings in {data.SettingsFile} can name another browser."),
      data.BrowserProfile(settings.Browser));

  /// <summary>Runs the reader. Settings that cannot be used are tried again, as the parent may correct them.</summary>
  private sealed class ReaderService(Func<DataDirectory> open, ILogger log) : BackgroundService
  {
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
      log.LogInformation("The reader has started.");
      using var data = open();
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

  private sealed class DeciderService(DataDirectory data, ILogger log, IWindowsSessions? sessions = null, IChildPrograms? programs = null) : BackgroundService
  {
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
      log.LogInformation("The decider has started.{Mode}", sessions is null ? " It only reports what this PC would do, and locks nothing." : "");
      var usedTime = sessions is null ? null : new UsedTime(sessions, new(data.DeciderFile), log);
      // Ends the apps too, as an update could not replace their files otherwise.
      using var apps = sessions is null || programs is null ? null : new ChildApps(sessions, programs, log, usedTime);
      await new DeciderLoop(data, log, TimeProvider.System.GetUtcNow(), sessions is null ? null : new(sessions, log, programs), apps, usedTime).RunAsync(TimeProvider.System, stoppingToken);
    }
  }
}
