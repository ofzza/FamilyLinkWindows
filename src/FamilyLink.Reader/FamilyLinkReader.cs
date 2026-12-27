using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using FamilyLink.Core;
using Microsoft.Playwright;

namespace FamilyLink.Reader;

/// <summary>
/// Reads Family Link inside its own page, in a hidden browser with a profile that only this program uses.
/// Playwright talks to the browser over a pipe, so it opens no port that other programs could reach the parent's
/// session through.
/// </summary>
/// <param name="browserPath">The installed Edge or Chrome.</param>
/// <param name="profileDirectory">Where the browser keeps the parent's session. Nobody else may be able to read it.</param>
public sealed partial class FamilyLinkReader(string browserPath, string profileDirectory) : IFamilyLinkReader
{
  private const string Url = "https://familylink.google.com/";
  private const string Json = "application/json";
  private const string JsonList = "application/json+protobuf";
  private static readonly TimeSpan PageTimeout = TimeSpan.FromSeconds(60);
  // Each request ends by itself after 20 seconds, so this is only reached when the page hangs.
  private static readonly TimeSpan ScriptTimeout = TimeSpan.FromSeconds(60);
  private static readonly string Script = LoadScript();

  private sealed record Request(string Path, string[][] Parameters, string Type);

  private IPlaywright? _playwright;
  private IBrowserContext? _browser;

  /// <summary>Whether the page shows an error of the browser instead of Family Link.</summary>
  private bool _isPageBroken;

  /// <summary>Lets a test answer instead of Google.</summary>
  internal Func<IBrowserContext, Task>? BrowserStarted { get; init; }

  public async Task<IReadOnlyList<Child>> ListChildrenAsync(CancellationToken cancellationToken = default)
  {
    var children = Family.Children((await AskAsync([new("families/mine/members", [], Json)], cancellationToken))[0]);
    if (children.Count == 0)
    {
      return children;
    }
    var devices = await AskAsync([.. children.Select(c => new Request(
      $"people/{Uri.EscapeDataString(c.Id)}/appsandusage",
      [["capabilities", "CAPABILITY_APP_USAGE_SESSION"], ["capabilities", "CAPABILITY_SUPERVISION_CAPABILITIES"]],
      Json))], cancellationToken);
    return [.. children.Zip(devices, (child, answer) => child with { Devices = Family.Devices(answer) })];
  }

  public async Task<IReadOnlyDictionary<string, ScreenTimeRules>> ReadRulesAsync(string childId, DateTimeOffset now, TimeZoneInfo timeZone, CancellationToken cancellationToken = default)
  {
    var child = Uri.EscapeDataString(childId);
    string[] schoolTime = ["capabilities", "TIME_LIMIT_CLIENT_CAPABILITY_SCHOOLTIME"];
    var answers = await AskAsync(
      [
        new($"people/{child}/timeLimit", [schoolTime, ["timeLimitKey.type", "SUPERVISED_DEVICES"]], JsonList),
        new($"people/{child}/appliedTimeLimits", [schoolTime], JsonList),
      ], cancellationToken);
    return TimeLimits.Read(answers[0], answers[1], now, timeZone);
  }

  /// <summary>
  /// How to open the window to sign in with, for a program that has to open it as another Windows user. It is a normal
  /// browser without automation, as Google often refuses to sign in to an automated one.
  /// </summary>
  public static ProcessStartInfo SignInWindow(string browserPath, string profileDirectory)
  {
    var start = new ProcessStartInfo(browserPath);
    foreach (var argument in new[] { $"--user-data-dir={profileDirectory}", "--no-first-run", "--no-default-browser-check", Url })
    {
      start.ArgumentList.Add(argument);
    }
    return start;
  }

  public async Task SignInAsync(bool startOver, CancellationToken cancellationToken = default)
  {
    // Two browsers cannot use the same profile at once.
    await CloseAsync();
    try
    {
      if (startOver && Directory.Exists(profileDirectory))
      {
        Directory.Delete(profileDirectory, recursive: true);
      }
      Directory.CreateDirectory(profileDirectory);
      using var process = Process.Start(SignInWindow(browserPath, profileDirectory)) ?? throw new FamilyLinkException(ReadProblem.BrowserFailed, "The browser did not start.");
      await process.WaitForExitAsync(cancellationToken);
    }
    catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException)
    {
      throw new FamilyLinkException(ReadProblem.BrowserFailed, $"The browser could not be opened: {e.Message}", e);
    }
  }

  public async ValueTask DisposeAsync() => await CloseAsync();

  private async Task<IReadOnlyList<AnswerPart>> AskAsync(Request[] requests, CancellationToken cancellationToken)
  {
    // Nobody has signed in yet, so there is no need to ask Google.
    if (!Directory.Exists(profileDirectory))
    {
      throw new FamilyLinkException(ReadProblem.SignedOut, "Nobody has signed in to Google yet.");
    }
    var browser = await OpenAsync(cancellationToken);
    try
    {
      var page = await FindPageAsync(browser);
      // Loading the page each time lets Google renew the session, as it does for a normal visitor.
      var response = await page.GotoAsync(Url, new() { WaitUntil = WaitUntilState.Load, Timeout = (float)PageTimeout.TotalMilliseconds }).WaitAsync(cancellationToken);
      CheckPage(new(page.Url), response?.Status);
      // Playwright turns these into JavaScript values, which it can only do with lists and dictionaries.
      var argument = requests.Select(r => new Dictionary<string, object> { ["path"] = r.Path, ["parameters"] = r.Parameters, ["type"] = r.Type }).ToArray();
      var result = await page.EvaluateAsync<string>(Script, argument).WaitAsync(ScriptTimeout, cancellationToken);
      return ReadResult(result, requests);
    }
    catch (Exception e) when (e is PlaywrightException or TimeoutException)
    {
      // Without a network, the browser itself is fine. Otherwise it may have died, so the next read starts a new one.
      if (NetworkError().Match(e.Message) is { Success: true } error)
      {
        _isPageBroken = true;
        throw new FamilyLinkException(ReadProblem.Unreachable, $"There is no connection to Family Link ({error.Value}).", e);
      }
      await CloseAsync();
      throw new FamilyLinkException(ReadProblem.Unreachable, $"The Family Link page could not be loaded: {FirstLine(e)}", e);
    }
    catch (OperationCanceledException)
    {
      await CloseAsync();
      throw;
    }
  }

  private async Task<IPage> FindPageAsync(IBrowserContext browser)
  {
    if (browser.Pages.Count > 0 && !_isPageBroken)
    {
      return browser.Pages[0];
    }
    // The browser may still be loading its own error page, which would interrupt the next attempt. The new page comes
    // first, as a browser can end with its last page.
    var broken = browser.Pages.ToList();
    var page = await browser.NewPageAsync();
    foreach (var old in broken)
    {
      await old.CloseAsync();
    }
    _isPageBroken = false;
    return page;
  }

  internal static void CheckPage(Uri page, int? status)
  {
    if (page.Host != new Uri(Url).Host)
    {
      // A network that asks people to sign in to it shows its own page instead, which has nothing to do with Google.
      throw page.Host.EndsWith(".google.com", StringComparison.Ordinal)
        ? new FamilyLinkException(ReadProblem.SignedOut, "The Google sign-in has expired.")
        : new FamilyLinkException(ReadProblem.Unreachable, "The network shows another page instead of Family Link.");
    }
    if (status is >= 500)
    {
      throw new FamilyLinkException(ReadProblem.Unreachable, $"The Family Link page answered with HTTP {status}.");
    }
  }

  private static List<AnswerPart> ReadResult(string result, Request[] requests)
  {
    var root = JsonDocument.Parse(result).RootElement;
    if (root.TryGetProperty("answers", out var answers))
    {
      return [.. answers.EnumerateArray().Zip(requests, (answer, request) => new AnswerPart(answer, request.Path.Split('/')[^1]))];
    }
    var problem = Enum.Parse<ReadProblem>(root.GetProperty("problem").GetString()!);
    var detail = root.TryGetProperty("detail", out var d) ? $" ({d.GetString()})" : "";
    throw new FamilyLinkException(problem, problem switch
    {
      ReadProblem.SignedOut => $"The Google sign-in has expired{detail}.",
      ReadProblem.Unreachable => $"Family Link does not answer{detail}.",
      _ => $"Family Link has changed, and this program does not understand it{detail}.",
    });
  }

  private async Task<IBrowserContext> OpenAsync(CancellationToken cancellationToken)
  {
    if (_browser is not null)
    {
      return _browser;
    }
    try
    {
      _playwright ??= await Playwright.CreateAsync();
      _browser = await _playwright.Chromium.LaunchPersistentContextAsync(profileDirectory, new()
      {
        ExecutablePath = browserPath,
        Headless = true,
        ChromiumSandbox = true,
      });
      if (BrowserStarted is not null)
      {
        await BrowserStarted(_browser);
      }
      cancellationToken.ThrowIfCancellationRequested();
      return _browser;
    }
    catch (Exception e) when (e is PlaywrightException or TimeoutException)
    {
      await CloseAsync();
      throw new FamilyLinkException(ReadProblem.BrowserFailed, $"The hidden browser could not be started: {FirstLine(e)}", e);
    }
  }

  private async Task CloseAsync()
  {
    var (browser, playwright) = (_browser, _playwright);
    (_browser, _playwright, _isPageBroken) = (null, null, false);
    try
    {
      if (browser is not null)
      {
        await browser.CloseAsync();
      }
    }
    catch (PlaywrightException)
    {
      // Already gone, which is probably why it is being closed.
    }
    playwright?.Dispose();
  }

  /// <summary>The browser's own name for what is wrong with the network, which can be looked up.</summary>
  [GeneratedRegex("ERR_[A-Z_]+")]
  private static partial Regex NetworkError();

  // The lines after it are Playwright's own log.
  private static string FirstLine(Exception e) => e.Message.Split('\n')[0].TrimEnd();

  private static string LoadScript()
  {
    using var stream = typeof(FamilyLinkReader).Assembly.GetManifestResourceStream("ask.js")
      ?? throw new InvalidOperationException("ask.js is missing from the build.");
    using var reader = new StreamReader(stream);
    // Playwright expects a function on its own, without comments before it or a semicolon after it.
    var text = reader.ReadToEnd();
    return text[text.IndexOf("async (requests) =>", StringComparison.Ordinal)..].TrimEnd().TrimEnd(';');
  }
}
