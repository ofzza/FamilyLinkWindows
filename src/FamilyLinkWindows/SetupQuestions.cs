using Ofzza.SelfManagedService;

namespace FamilyLinkWindows;

/// <summary>What the parent is asked before anything is installed or uninstalled.</summary>
/// <param name="account">The Windows user of the reader.</param>
/// <param name="input">What the parent types, or <see langword="null"/> when nobody can answer.</param>
internal sealed class SetupQuestions(ReaderAccount account, TextReader? input)
{
  /// <summary>Arguments would be kept for the service, which knows none.</summary>
  /// <param name="setup">What is known before.</param>
  /// <param name="hasDesktopRuntime">Whether the child's app can run on this PC.</param>
  public static IReadOnlyList<string>? BeforeInstall(SetupContext setup, bool hasDesktopRuntime)
  {
    if (RefuseArguments(setup, "--install"))
    {
      return null;
    }
    if (!hasDesktopRuntime)
    {
      setup.Output.WriteLine(ChildAppSetup.DesktopRuntimeIsMissing);
      return null;
    }
    return setup.Arguments;
  }

  /// <returns>The arguments to go on with, or <see langword="null"/> when there is nothing to do.</returns>
  public IReadOnlyList<string>? BeforeUninstall(SetupContext setup)
  {
    if (RefuseArguments(setup, "--uninstall"))
    {
      return null;
    }
    if (setup.InstalledBefore.Count == 0)
    {
      return account.IsLeft ? setup.Arguments : null;
    }
    if (setup.Purge || setup.SharedDirectory is null || input is null)
    {
      return setup.Arguments;
    }
    setup.Output.WriteLine("This removes the program and its Google sign-in.");
    while (true)
    {
      setup.Output.Write("Delete the settings too, such as which child each Windows account belongs to? [y/N] ");
      setup.Output.Flush();
      switch (input.ReadLine()?.Trim().ToUpperInvariant())
      {
        case "Y" or "YES": return [.. setup.Arguments, "--purge"];
        case null or "" or "N" or "NO": return setup.Arguments;
      }
    }
  }

  private static bool RefuseArguments(SetupContext setup, string flag)
  {
    if (setup.Arguments.Count == 0)
    {
      return false;
    }
    setup.Output.WriteLine($"'{setup.Arguments[0]}' is not known together with {flag}. See --help.");
    return true;
  }
}
