namespace FamilyLink.Reader.Tests;

/// <summary>What the reader does without a browser. The rest is in the classes that derive from <see cref="BrowserTest"/>.</summary>
public sealed class FamilyLinkReaderTests : IDisposable
{
  private readonly string _profile = Directory.CreateTempSubdirectory("FamilyLinkReaderTests-").FullName;

  public void Dispose() => Directory.Delete(_profile, recursive: true);

  [Fact]
  public async Task BeforeTheFirstSignIn_NoBrowserIsStarted()
  {
    await using var reader = new FamilyLinkReader("does-not-exist", Path.Combine(_profile, "new"), Answers.Zagreb);

    var problem = await Assert.ThrowsAsync<FamilyLinkException>(() => reader.ListChildrenAsync(TestContext.Current.CancellationToken));

    Assert.Equal(ReadProblem.SignedOut, problem.Problem);
  }

  [Fact]
  public async Task AWindowThatCannotBeOpened_IsReported()
  {
    await using var reader = new FamilyLinkReader(Path.Combine(_profile, "does-not-exist"), Path.Combine(_profile, "new"), Answers.Zagreb);

    var problem = await Assert.ThrowsAsync<FamilyLinkException>(() => reader.SignInAsync(startOver: false, TestContext.Current.CancellationToken));

    Assert.Equal(ReadProblem.BrowserFailed, problem.Problem);
  }

  /// <summary>A hotel's network must not look as if the sign-in had expired, as a parent could do nothing about it.</summary>
  [Theory]
  [InlineData("https://accounts.google.com/signin", 200, ReadProblem.SignedOut)]
  [InlineData("https://login.hotel.example/", 200, ReadProblem.Unreachable)]
  [InlineData("https://google.com.hotel.example/", 200, ReadProblem.Unreachable)]
  [InlineData("https://familylink.google.com/", 503, ReadProblem.Unreachable)]
  public void AnotherPage_SaysWhatIsWrong(string page, int status, ReadProblem problem) =>
    Assert.Equal(problem, Assert.Throws<FamilyLinkException>(() => FamilyLinkReader.CheckPage(new(page), status)).Problem);
}
