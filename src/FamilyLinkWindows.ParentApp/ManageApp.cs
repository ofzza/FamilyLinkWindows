using System.Windows;
using FamilyLinkWindows.Messages;
using FamilyLink.Reader;

namespace FamilyLinkWindows.ParentApp;

/// <summary>Opens the window for changes. It works on the files of the installed program, as <c>--setup</c> does.</summary>
internal static class ManageApp
{
  /// <param name="page">Which page to begin with.</param>
  /// <param name="account">Which account to begin with there. It only decides what is shown first.</param>
  public static int Run(string page, string? account)
  {
    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
    Look.Prepare(app, Look.Theme);
    if (!Environment.IsPrivilegedProcess)
    {
      return Refuse("This window needs the approval of Windows. Open it with a button of the window next to the clock.");
    }
    // One for each session is enough. Another parent can have one too, as every change reads the settings again.
    using var only = new Mutex(false, @"Local\FamilyLinkWindows.ParentApp.Manage", out var isFirst);
    if (!isFirst)
    {
      return Refuse("The window for changes is already open.");
    }
    try
    {
      // Away from this thread, as it would wait for itself otherwise.
      var directories = Task.Run(Installation.FindDirectoriesAsync).GetAwaiter().GetResult();
      if (directories is null)
      {
        return Refuse("The installed program cannot be found. Use --install to repair it.");
      }
      using var data = DataDirectory.OfReader(directories.WorkingDirectory, directories.SharedDirectory);
      var service = new WindowsReaderService(() => Settings.Load(data.SettingsFile).Browser, data);
      var reader = new InstalledReader(data, service, new WindowsReaderUser(), TimeProvider.System);
      var control = new ParentControl(data, reader, new WindowsAccounts(), TimeProvider.System, SessionUser.FindId());
      return app.Run(new ManageWindow(control, [.. Enum.GetValues<BrowserKind>().Where(b => Browser.Find(b) is not null)], page, account));
    }
    catch (SettingsException e)
    {
      return Refuse(e.Message);
    }
  }

  private static int Refuse(string text)
  {
    MessageBox.Show(text, ParentTexts.AppName, MessageBoxButton.OK, MessageBoxImage.Information);
    return 1;
  }
}
