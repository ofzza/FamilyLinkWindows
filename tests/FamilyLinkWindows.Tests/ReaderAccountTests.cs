namespace FamilyLinkWindows.Tests;

public sealed class ReaderAccountTests : IDisposable
{
  private readonly string _directory = Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName;
  private readonly FakeWindows _windows = new();
  private readonly StringWriter _output = new();
  private readonly ReaderAccount _account;

  public ReaderAccountTests()
  {
    _account = new(_windows);
    Directory.CreateDirectory(Path.Combine(_directory, "browser-edge", "Default"));
    File.WriteAllText(Path.Combine(_directory, "browser-edge", "Default", "Cookies"), "secret");
    File.WriteAllText(Path.Combine(_directory, "family.json"), "{}");
  }

  public void Dispose()
  {
    if (Directory.Exists(_directory))
    {
      Directory.Delete(_directory, recursive: true);
    }
  }

  private bool SignInIsGone => !Directory.EnumerateFileSystemEntries(_directory).Any();

  private static ReaderUser Ours => new("S-1-5-21-1-1-1-1005", IsOurs: true, IsAdministrator: false);

  [Fact]
  public void TheFirstTime_AUserIsCreated()
  {
    var credentials = _account.Prepare(null, _output);

    Assert.Equal(["add source", "create"], _windows.Steps);
    Assert.Equal((ReaderAccount.UserName, _windows.UserPassword), (credentials.Name, credentials.Password));
    Assert.DoesNotContain(credentials.Password, _output.ToString(), StringComparison.Ordinal);
  }

  [Fact]
  public void EveryPassword_IsAnother() => Assert.NotEqual(ReaderAccount.NewPassword(), ReaderAccount.NewPassword());

  /// <summary>It could belong to a person, or have more rights than the reader should.</summary>
  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, true)]
  public void AUserThatIsNotOurs_OrIsAnAdministrator_IsLeftAlone(bool isOurs, bool isAdministrator)
  {
    _windows.User = Ours with { IsOurs = isOurs, IsAdministrator = isAdministrator };

    Assert.Throws<InvalidOperationException>(() => _account.Prepare(_directory, _output));

    Assert.Empty(_windows.Steps);
    Assert.False(SignInIsGone);
  }

  /// <summary>Installed again before Windows was restarted. Windows must not delete the user at its next start.</summary>
  [Fact]
  public void OurOwnUser_IsUsedAgain()
  {
    _windows.User = Ours;

    var credentials = _account.Prepare(_directory, _output);

    Assert.Equal(["add source", "remove task", "end processes", "enable"], _windows.Steps);
    Assert.Equal(_windows.UserPassword, credentials.Password);
    Assert.True(SignInIsGone);
  }

  /// <summary>The library does not clean up after an account that it never got.</summary>
  [Theory]
  [InlineData("add source")]
  [InlineData("create")]
  public void WhenCreatingTheUserFails_NothingIsLeft(string step)
  {
    _windows.FailsAt = step;

    Assert.Throws<InvalidOperationException>(() => _account.Prepare(null, _output));

    Assert.Null(_windows.User);
    Assert.Contains("remove source", _windows.Steps);
  }

  [Fact]
  public void Uninstalling_DeletesTheSignInFirst_AndTheUserLast()
  {
    _windows.User = Ours;

    _account.Remove(_directory, _output);

    Assert.Equal(["end processes", "remove source", "delete", "remove task"], _windows.Steps);
    Assert.True(SignInIsGone);
    Assert.False(_account.IsLeft);
  }

  [Fact]
  public void WhileWindowsUsesTheFolder_TheUserIsSwitchedOff_AndDeletedAtTheNextStart()
  {
    _windows.User = Ours;
    _windows.IsFolderInUse = true;

    _account.Remove(_directory, _output);

    Assert.Equal(["end processes", "remove source", "delete", "disable", "add task"], _windows.Steps);
    Assert.True(SignInIsGone);
    Assert.True(_account.IsLeft);
    Assert.Contains("deletes both at its next start", _output.ToString(), StringComparison.Ordinal);
  }

  [Fact]
  public void WithoutTheTask_TheParentIsToldToUninstallAgain()
  {
    _windows.User = Ours;
    _windows.IsFolderInUse = true;
    _windows.FailsAt = "add task";

    _account.Remove(_directory, _output);

    Assert.Contains("Restart Windows and use --uninstall again", _output.ToString(), StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("end processes")]
  [InlineData("remove source")]
  [InlineData("delete")]
  public void AfterAFailure_UninstallingAgainFinishesIt(string step)
  {
    _windows.User = Ours;
    _windows.FailsAt = step;
    Assert.Throws<InvalidOperationException>(() => _account.Remove(_directory, _output));
    Assert.True(_account.IsLeft);

    _windows.FailsAt = null;
    _account.Remove(_directory, _output);

    Assert.True(SignInIsGone);
    Assert.False(_account.IsLeft);
  }

  [Fact]
  public void SomebodyElsesUser_IsNeverRemoved()
  {
    _windows.User = Ours with { IsOurs = false };

    Assert.False(_account.IsLeft);
    _account.Remove(_directory, _output);

    Assert.Equal(["remove source"], _windows.Steps);
    Assert.NotNull(_windows.User);
  }
}
