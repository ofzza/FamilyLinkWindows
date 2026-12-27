using System.Diagnostics;

namespace FamilyLinkWindows.Tests;

/// <summary>Runs the real program, as far as that touches nothing on the PC.</summary>
public sealed class ProgramTests
{
  private static async Task<(int ExitCode, string Output)> Run(params string[] arguments)
  {
    var library = typeof(Settings).Assembly.Location;
    // On Windows, it only manages itself when it is started as people start it.
    var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? Path.ChangeExtension(library, ".exe") : "dotnet")
    {
      RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
    };
    if (!OperatingSystem.IsWindows())
    {
      start.ArgumentList.Add(library);
    }
    foreach (var argument in arguments)
    {
      start.ArgumentList.Add(argument);
    }
    using var process = Process.Start(start)!;
    process.StandardInput.Close();
    var output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
    var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
    await process.WaitForExitAsync(TestContext.Current.CancellationToken);
    return (process.ExitCode, await output + await error);
  }

  [Fact]
  public async Task OnOtherSystems_ItSaysThatItOnlyWorksOnWindows()
  {
    Assert.SkipWhen(OperatingSystem.IsWindows(), "Needs another system than Windows.");

    Assert.Equal((1, "This program only works on Windows."), await Run("--help") is var (code, output) ? (code, output.Trim()) : default);
  }

  [Fact]
  public async Task TheHelp_NamesSetup()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");

    var (code, output) = await Run("--help");

    Assert.Equal(0, code);
    Assert.Contains("--setup", output, StringComparison.Ordinal);
  }

  /// <summary>
  /// Half a program must not be installed. Only tried on GitHub, as a mistake here would install it on somebody's PC.
  /// </summary>
  [Fact]
  public async Task Installing_IsRefusedForNow()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows() && Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true", "Needs Windows on GitHub.");

    var (code, output) = await Run("--install");

    Assert.NotEqual(0, code);
    Assert.Contains("Installing is not possible yet", output, StringComparison.Ordinal);
  }

  /// <summary>With a typing mistake, it must not start to do something else.</summary>
  [Fact]
  public async Task AnUnknownArgument_IsRefused()
  {
    Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs Windows.");

    var (code, output) = await Run("--setpu");

    Assert.Equal(1, code);
    Assert.Contains("'--setpu' is not known here", output, StringComparison.Ordinal);
  }
}
