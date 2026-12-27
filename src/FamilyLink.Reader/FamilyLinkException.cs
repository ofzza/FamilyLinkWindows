namespace FamilyLink.Reader;

/// <summary>Why Family Link could not be read, which decides what a parent can do about it.</summary>
public enum ReadProblem
{
  /// <summary>There is no connection, or Google has a problem. It may work again by itself.</summary>
  Unreachable,

  /// <summary>A parent has to sign in to Google.</summary>
  SignedOut,

  /// <summary>Family Link answers, but not in the way this program knows. It probably needs an update.</summary>
  NotUnderstood,

  /// <summary>The browser that reads Family Link could not be started.</summary>
  BrowserFailed,
}

/// <summary>Family Link could not be read. The message never contains anything from Google's answer.</summary>
public sealed class FamilyLinkException(ReadProblem problem, string message, Exception? innerException = null)
  : Exception(message, innerException)
{
  public ReadProblem Problem { get; } = problem;
}
