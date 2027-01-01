using Ofzza.SelfManagedService;

namespace FamilyLinkWindows.Tests;

public sealed class SetupQuestionsTests
{
  private readonly FakeWindows _windows = new();
  private readonly StringWriter _output = new();

  private SetupContext Context(bool isInstalled = true, bool purge = false, params string[] arguments) => new()
  {
    Arguments = arguments,
    InstalledBefore = isInstalled ? ["reader"] : [],
    InstalledNow = [],
    InstalledArguments = new Dictionary<string, IReadOnlyList<string>>(),
    SharedDirectory = "shared",
    Purge = purge,
    Output = _output,
  };

  private IReadOnlyList<string>? Ask(SetupContext context, string? answers) =>
    new SetupQuestions(new(_windows), answers is null ? null : new StringReader(answers)).BeforeUninstall(context);

  [Theory]
  [InlineData("y", true)]
  [InlineData("what?\nYES", true)]
  [InlineData("", false)]
  [InlineData("n", false)]
  public void TheSettings_AreOnlyDeletedAfterAYes(string answers, bool deletes) =>
    Assert.Equal(deletes ? ["--purge"] : [], Ask(Context(), answers)!);

  [Fact]
  public void WithPurge_OrWhenNobodyCanAnswer_NothingIsAsked()
  {
    Assert.Empty(Ask(Context(purge: true), "n")!);
    Assert.Empty(Ask(Context(), null)!);
    Assert.Empty(_output.ToString());
  }

  /// <summary>After a restart, it finishes what Windows did not allow before.</summary>
  [Fact]
  public void WhenNothingIsInstalled_ItGoesOnOnlyWhileTheUserIsLeft()
  {
    Assert.Null(Ask(Context(isInstalled: false), "y"));

    _windows.User = new("S-1-5-21-1-1-1-1005", IsOurs: true, IsAdministrator: false);
    Assert.Empty(Ask(Context(isInstalled: false), "y")!);
  }

  /// <summary>With a typing mistake, it must not do something else.</summary>
  [Fact]
  public void UnknownArguments_AreRefused()
  {
    Assert.Null(SetupQuestions.BeforeInstall(Context(arguments: "--setpu"), hasDesktopRuntime: true));
    Assert.Null(Ask(Context(arguments: "--purg"), "y"));
    Assert.Contains("'--purg' is not known", _output.ToString(), StringComparison.Ordinal);
    Assert.NotNull(SetupQuestions.BeforeInstall(Context(), hasDesktopRuntime: true));
  }

  /// <summary>The child would get no warnings otherwise, and nobody would notice.</summary>
  [Fact]
  public void WithoutTheDesktopRuntime_NothingIsInstalled()
  {
    var output = new StringWriter();
    var setup = new SetupContext { Arguments = [], InstalledBefore = [], InstalledNow = [], InstalledArguments = new Dictionary<string, IReadOnlyList<string>>(), Output = output };

    Assert.Null(SetupQuestions.BeforeInstall(setup, hasDesktopRuntime: false));
    Assert.Contains("https://dotnet.microsoft.com/download/dotnet/10.0", output.ToString(), StringComparison.Ordinal);
  }

  /// <summary>Only the first time, as a parent can have decided otherwise since. A child at the PC does not count.</summary>
  [Fact]
  public void WhoeverInstalls_GetsTheParentsApp()
  {
    var file = Path.Combine(Directory.CreateTempSubdirectory("FamilyLinkWindowsTests-").FullName, "settings.json");
    var parent = new Named("S-1-5-21-1-1-1-1000", "parent");
    try
    {
      new Settings { UseFamilyLink = true, Assignments = [Samples.AnasPhone] }.Save(file);
      Assert.Null(AppSetup.AddFirstParent(file, null));
      Assert.Null(AppSetup.AddFirstParent(file, Samples.AnasPhone.Account));
      Assert.Null(Settings.Load(file).Parents);

      Assert.StartsWith("parent gets the parent's app", AppSetup.AddFirstParent(file, parent), StringComparison.Ordinal);
      Assert.Equal([parent], Settings.Load(file).Parents!);
      Assert.Null(AppSetup.AddFirstParent(file, parent with { Id = "S-1-5-21-1-1-1-1009" }));
      Settings.Change(file, s => s.SetParent(parent, false));
      Assert.Null(AppSetup.AddFirstParent(file, parent));

      // The rest of the installation is fine.
      File.WriteAllText(file, "nothing");
      Assert.StartsWith("Nobody gets the parent's app yet.", AppSetup.AddFirstParent(file, parent), StringComparison.Ordinal);
    }
    finally
    {
      Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
    }
  }
}
