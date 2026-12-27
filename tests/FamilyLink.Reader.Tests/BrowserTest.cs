using System.Net;
using Microsoft.Playwright;

namespace FamilyLink.Reader.Tests;

/// <summary>
/// Runs the real script in a real browser. The test answers every request itself, so nothing reaches Google, and the
/// sign-in is invented. Starting a browser takes seconds, and xUnit runs classes at the same time, but not the tests in
/// one. So each of these tests has a class of its own.
/// </summary>
public abstract class BrowserTest : IDisposable
{
  protected const string InventedKey = "AIzaINVENTED-INVENTED-INVENTED-INVENTED";
  private const string Page = $"<html><script>var key = '{InventedKey}';</script></html>";
  private const string OneChild = """
    { "members": [{ "userId": "child-1", "profile": { "displayName": "Ana" }, "memberSupervisionInfo": { "isSupervisedMember": true } }] }
    """;
  private const string OneDevice = """{ "deviceInfo": [{ "deviceId": "device-phone", "displayInfo": { "model": "Phone 1" } }] }""";

  private readonly string _profile = Directory.CreateTempSubdirectory("FamilyLinkReaderTests-").FullName;
  protected List<IRequest> Requests { get; } = [];

  public void Dispose()
  {
    GC.SuppressFinalize(this);
    for (var attempt = 1; ; attempt++)
    {
      try
      {
        Directory.Delete(_profile, recursive: true);
        return;
      }
      // The browser can take a moment to let go of its files.
      catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 50)
      {
        Thread.Sleep(100);
      }
    }
  }

  protected sealed record Answer(string Body, int Status = 200);

  protected FamilyLinkReader Reader(Func<string, Answer?> answer, bool isSignedIn = true, string page = Page, Action<IBrowserContext>? onStarted = null, Func<bool>? isOffline = null) =>
    new(OperatingSystem.IsWindows() ? Browser.Find(BrowserKind.Edge)! : "", _profile)
    {
      BrowserStarted = async browser =>
      {
        onStarted?.Invoke(browser);
        if (isSignedIn)
        {
          await browser.AddCookiesAsync([new() { Name = "SAPISID", Value = "invented", Domain = ".google.com", Path = "/", Secure = true }]);
        }
        await browser.RouteAsync("**/*", async route =>
        {
          var url = new Uri(route.Request.Url);
          if (isOffline?.Invoke() == true)
          {
            await route.AbortAsync("internetdisconnected");
            return;
          }
          if (url.Host == "familylink.google.com")
          {
            await route.FulfillAsync(new() { ContentType = "text/html", Body = page });
            return;
          }
          var headers = new Dictionary<string, string>
          {
            ["Access-Control-Allow-Origin"] = "https://familylink.google.com",
            ["Access-Control-Allow-Credentials"] = "true",
            ["Access-Control-Allow-Headers"] = "authorization,content-type,x-goog-api-key,x-goog-authuser",
          };
          if (route.Request.Method != "OPTIONS")
          {
            Requests.Add(route.Request);
          }
          var name = url.AbsolutePath.Split('/')[^1];
          if (route.Request.Method == "OPTIONS")
          {
            await route.FulfillAsync(new() { Status = (int)HttpStatusCode.NoContent, Headers = headers });
          }
          else if (answer(name) is { } found)
          {
            await route.FulfillAsync(new() { Status = found.Status, Body = found.Body, ContentType = "application/json", Headers = headers });
          }
          else
          {
            await route.AbortAsync();
          }
        });
      },
    };

  protected static Answer? Family(string name) => name switch
  {
    "members" => new(OneChild),
    "appsandusage" => new(OneDevice),
    "timeLimit" => new(Answers.Weekly().ToJsonString()),
    "appliedTimeLimits" => new(Answers.Applied(Answers.Action(1, Answers.At(25, 17))).ToJsonString()),
    _ => null,
  };

  protected static async Task<FamilyLinkException> ProblemOf(FamilyLinkReader reader)
  {
    await using (reader)
    {
      return await Assert.ThrowsAsync<FamilyLinkException>(() => reader.ReadRulesAsync("child-1", Answers.Now, Answers.Zagreb, TestContext.Current.CancellationToken));
    }
  }
}
