using System.Diagnostics;
using FamilyLink.Reader;
using FamilyLinkWindows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Ofzza.SelfManagedService;

const int Failed = 1;

if (!OperatingSystem.IsWindows())
{
  Console.Error.WriteLine("This program only works on Windows.");
  return Failed;
}

return args is [var only] && IsFlag(only, "setup")
  ? await SetUpAsync()
  : await ServiceProgram.RunAsync(args, new()
  {
    Name = "FamilyLinkWindows",
    DisplayName = "Family Link for Windows",
    Description = "Applies a child's Family Link screen-time rules to this PC.",
    Account = ServiceAccount.Limited,
    ArgumentsHelp = """
        --setup    Sign in to Google, and choose which child and device this PC follows

      Without an argument, it reads the rules and shows what the PC would do. It locks nothing.
      """,
    BeforeInstall = _ =>
    {
      Console.Error.WriteLine("Installing is not possible yet. For now, this program only runs by hand.");
      return Task.FromResult<IReadOnlyList<string>?>(null);
    },
  }, AddDryRun);

void AddDryRun(HostApplicationBuilder builder)
{
  if (args.Length > 0)
  {
    throw new InvalidOperationException($"'{args[0]}' is not known here. See --help.");
  }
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

static async Task<int> SetUpAsync()
{
  try
  {
    using var data = DataDirectory.Open(DataDirectory.ByHand);
    var settings = Settings.Load(data.SettingsFile);
    await using var reader = CreateReader(settings, data);
    // Windows shows nothing of what runs in session 0, which is also where SSH puts its commands.
    using var process = Process.GetCurrentProcess();
    var setup = new Setup(reader, new WindowsAccounts(), s => s.Save(data.SettingsFile), process.SessionId != 0,
      TimeProvider.System, TimeZoneInfo.Local, TimeZoneInfo.GetSystemTimeZones(), Console.In, Console.Out);
    return await setup.RunAsync(settings, CancellationToken.None) ? 0 : Failed;
  }
  catch (SettingsException e)
  {
    Console.Error.WriteLine(e.Message);
    return Failed;
  }
}

static FamilyLinkReader CreateReader(Settings settings, DataDirectory data) =>
  new(Browser.Find(settings.Browser) ?? throw new SettingsException($"{settings.Browser} is not installed. The settings in {data.SettingsFile} can name another browser."),
    data.BrowserProfile(settings.Browser));

static bool IsFlag(string argument, string name) =>
  new[] { $"--{name}", $"/{name}" }.Contains(argument, StringComparer.OrdinalIgnoreCase);

internal sealed class DryRunService(DryRun dryRun) : BackgroundService
{
  protected override Task ExecuteAsync(CancellationToken stoppingToken) => dryRun.RunAsync(TimeProvider.System, stoppingToken);
}
