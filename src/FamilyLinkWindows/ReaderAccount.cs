using System.Security.Cryptography;
using Ofzza.SelfManagedService;

namespace FamilyLinkWindows;

/// <param name="Id">The security identifier.</param>
/// <param name="IsOurs">Whether this program has created it.</param>
/// <param name="IsAdministrator">Whether somebody has made it an administrator since.</param>
internal sealed record ReaderUser(string Id, bool IsOurs, bool IsAdministrator);

/// <summary>What Windows does for the user of the reader. Everything except <see cref="Find"/> needs administrator rights.</summary>
internal interface IReaderUser
{
  /// <returns>The user with the name that the reader uses, whoever has created it.</returns>
  ReaderUser? Find();

  /// <summary>Creates a standard user that is marked as ours, and not offered on the sign-in screen.</summary>
  void Create(string password);

  /// <summary>Makes the existing user usable again.</summary>
  void Enable(string password);

  void Disable();

  /// <summary>Changes the password. Whatever the old one had encrypted becomes unreadable.</summary>
  void SetPassword(string password);

  /// <summary>Ends everything that runs as the user, such as the helpers of the browser.</summary>
  void EndProcesses(string id);

  /// <summary>Deletes the user with its own folder.</summary>
  /// <returns><see langword="false"/> when Windows still uses the folder. Nothing is deleted then.</returns>
  bool TryDelete(string id);

  /// <summary>Lets Windows delete the user with its folder at the next start.</summary>
  void DeleteAtNextStart(string id);

  void DoNotDeleteAtNextStart();

  /// <summary>Registers the name under which the services write to the event log, as a limited user cannot do that.</summary>
  void AddEventSource();

  void RemoveEventSource();
}

/// <summary>
/// Creates the Windows user of the reader when installing, and removes it when uninstalling, together with the Google
/// sign-in. Each part can be repeated after a failure.
/// </summary>
internal sealed class ReaderAccount(IReaderUser user)
{
  public const string UserName = "FamilyLinkWindows";

  public AccountCredentials Prepare(string? workingDirectory, TextWriter output)
  {
    var existing = user.Find();
    if (existing is { IsOurs: false })
    {
      throw new InvalidOperationException($"there already is a Windows user {UserName} that this program has not created. Rename or delete it first.");
    }
    if (existing is { IsAdministrator: true })
    {
      throw new InvalidOperationException($"the Windows user {UserName} is an administrator now, which is too much for reading Family Link. Make it a standard user again first.");
    }
    var password = NewPassword();
    try
    {
      user.AddEventSource();
      if (existing is null)
      {
        output.WriteLine($"Creating the Windows user {UserName}, which reads Family Link...");
        user.Create(password);
      }
      else
      {
        output.WriteLine($"Using the Windows user {UserName} again, from an earlier installation...");
        user.DoNotDeleteAtNextStart();
        user.EndProcesses(existing.Id);
        // The new password makes an old sign-in unreadable.
        DeleteSignIn(workingDirectory);
        user.Enable(password);
      }
    }
    catch (Exception)
    {
      // The library only cleans up after an account that it was given.
      try
      {
        Remove(workingDirectory, output);
      }
      catch (Exception e)
      {
        output.WriteLine($"Not everything could be undone: {e.Message} Use --uninstall to finish it.");
      }
      throw;
    }
    return new(UserName, password);
  }

  /// <summary>Whether <see cref="Remove"/> still has something to do.</summary>
  public bool IsLeft => user.Find() is { IsOurs: true };

  /// <summary>
  /// The sign-in goes first, as it matters most. The user goes last, as it shows that something is left when a step fails.
  /// </summary>
  public void Remove(string? workingDirectory, TextWriter output)
  {
    var existing = user.Find() is { IsOurs: true } ours ? ours : null;
    if (existing is not null)
    {
      user.EndProcesses(existing.Id);
    }
    if (DeleteSignIn(workingDirectory))
    {
      output.WriteLine("The Google sign-in is deleted.");
    }
    user.RemoveEventSource();
    if (existing is null)
    {
      return;
    }
    if (user.TryDelete(existing.Id))
    {
      user.DoNotDeleteAtNextStart();
      output.WriteLine($"Removed the Windows user {UserName}.");
      return;
    }
    user.Disable();
    try
    {
      user.DeleteAtNextStart(existing.Id);
      output.WriteLine($"Windows still uses the folder of the user {UserName}. The user is switched off, and Windows deletes both at its next start.");
    }
    catch (Exception e)
    {
      output.WriteLine($"Windows still uses the folder of the user {UserName}, so the user is only switched off. Restart Windows and use --uninstall again to delete both. ({e.Message})");
    }
  }

  /// <summary>Only ever kept in memory. The end satisfies any rule about which characters it needs.</summary>
  public static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)) + "a!";

  /// <returns>Whether there was anything of the reader.</returns>
  private static bool DeleteSignIn(string? workingDirectory)
  {
    if (!Directory.Exists(workingDirectory) || !Directory.EnumerateFileSystemEntries(workingDirectory).Any())
    {
      return false;
    }
    DataDirectory.DeleteContent(workingDirectory);
    return true;
  }
}
