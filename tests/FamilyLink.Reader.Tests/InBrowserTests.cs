using FamilyLink.Core;
using Microsoft.Playwright;

namespace FamilyLink.Reader.Tests;

public sealed class ReadingTests : BrowserTest
{
  [BrowserFact]
  public async Task TheFamilyAndItsRules_AreRead_WithoutChangingAnything()
  {
    await using var reader = Reader(Family);

    var child = Assert.Single(await reader.ListChildrenAsync(TestContext.Current.CancellationToken));
    var rules = await reader.ReadRulesAsync(child.Id, Answers.Now, TestContext.Current.CancellationToken);

    Assert.Equal("Ana", child.Name);
    Assert.Equal([new("device-phone", "Phone 1")], child.Devices);
    Assert.IsType<ParentAction.Lock>(rules["device-phone"].Action);
    Assert.Equal(4, rules["device-phone"].Windows.Count);
    Assert.Equal(4, Requests.Count);
    // See must-have 13 of the specification: nothing is ever changed in Family Link.
    Assert.All(Requests, r => Assert.Equal("GET", r.Method));
    foreach (var request in Requests)
    {
      var headers = await request.AllHeadersAsync();
      Assert.Matches("^SAPISIDHASH [0-9]+_[0-9a-f]{40}$", headers["authorization"]);
      Assert.Equal(InventedKey, headers["x-goog-api-key"]);
    }
  }
}

public sealed class SignedOutTests : BrowserTest
{
  [BrowserFact]
  public async Task WithoutASignIn_AParentHasToSignIn()
  {
    Assert.Equal(ReadProblem.SignedOut, (await ProblemOf(Reader(Family, isSignedIn: false))).Problem);
    Assert.Empty(Requests);
  }
}

public sealed class RefusedAnswerTests : BrowserTest
{
  [BrowserFact]
  public async Task ARefusedAnswer_SaysWhatAParentCanDo()
  {
    var status = 0;
    await using var reader = Reader(_ => new("{}", status));
    foreach (var (next, problem) in new[]
    {
      (401, ReadProblem.SignedOut), (403, ReadProblem.NotUnderstood), (404, ReadProblem.NotUnderstood),
      (429, ReadProblem.Unreachable), (503, ReadProblem.Unreachable),
    })
    {
      status = next;
      var found = await Assert.ThrowsAsync<FamilyLinkException>(() => reader.ReadRulesAsync("child-1", Answers.Now, TestContext.Current.CancellationToken));
      Assert.Equal(problem, found.Problem);
      Assert.Contains($"HTTP {next}", found.Message, StringComparison.Ordinal);
      Assert.DoesNotContain("child-1", found.Message, StringComparison.Ordinal);
    }
  }
}

public sealed class NoAnswerTests : BrowserTest
{
  [BrowserFact]
  public async Task NoAnswer_IsNotTheParentsProblem() =>
    Assert.Equal(ReadProblem.Unreachable, (await ProblemOf(Reader(_ => null))).Problem);
}

public sealed class ChangedFormTests : BrowserTest
{
  [BrowserFact]
  public async Task AnAnswerInAnotherForm_IsNotUnderstood() =>
    Assert.Equal(ReadProblem.NotUnderstood, (await ProblemOf(Reader(_ => new("<html>")))).Problem);
}

public sealed class ChangedPageTests : BrowserTest
{
  [BrowserFact]
  public async Task APageWithoutAKey_IsNotUnderstood() =>
    Assert.Equal(ReadProblem.NotUnderstood, (await ProblemOf(Reader(Family, page: "<html></html>"))).Problem);
}

public sealed class RestartTests : BrowserTest
{
  /// <summary>Somebody can end it, or it can crash, and the read after that has to work again.</summary>
  [BrowserFact]
  public async Task ABrowserThatIsGone_IsStartedAgain()
  {
    IBrowserContext? first = null;
    await using var reader = Reader(Family, onStarted: browser => first ??= browser);
    await reader.ListChildrenAsync(TestContext.Current.CancellationToken);
    await first!.CloseAsync();

    var problem = await Assert.ThrowsAsync<FamilyLinkException>(() => reader.ListChildrenAsync(TestContext.Current.CancellationToken));

    Assert.Equal(ReadProblem.Unreachable, problem.Problem);
    Assert.Single(await reader.ListChildrenAsync(TestContext.Current.CancellationToken));
  }
}
