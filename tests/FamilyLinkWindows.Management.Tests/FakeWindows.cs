namespace FamilyLinkWindows.Tests;

/// <summary>Stands in for Windows: the user and the service of the reader. Notes the steps, and fails where a test wants it to.</summary>
internal sealed class FakeWindows : IReaderUser, IReaderService
{
  public List<string> Steps { get; } = [];
  public string? FailsAt { get; set; }

  public ReaderUser? User { get; set; }
  public string? UserPassword { get; private set; }
  public string? ServicePassword { get; private set; }
  public bool IsFolderInUse { get; set; }
  public bool IsRunning { get; set; }
  public bool IsDeciderRunning { get; set; } = true;

  /// <summary>What the reader does as soon as it runs, and what happens while the window is open.</summary>
  public Action OnStart { get; set; } = () => { };
  public Func<CancellationToken, Task> OnSignIn { get; set; } = _ => Task.CompletedTask;

  private void Step(string name)
  {
    Steps.Add(name);
    if (FailsAt == name)
    {
      throw new InvalidOperationException($"{name} failed.");
    }
  }

  public ReaderUser? Find() => User;

  public void Create(string password)
  {
    // The user can exist already when a later part of creating it fails.
    User = new("S-1-5-21-1-1-1-1005", IsOurs: true, IsAdministrator: false);
    UserPassword = password;
    Step("create");
  }

  public void Enable(string password)
  {
    UserPassword = password;
    Step("enable");
  }

  public void Disable() => Step("disable");

  public void EndProcesses(string id) => Step("end processes");

  public bool TryDelete(string id)
  {
    Step("delete");
    if (IsFolderInUse)
    {
      return false;
    }
    User = null;
    return true;
  }

  public void DeleteAtNextStart(string id) => Step("add task");
  public void DoNotDeleteAtNextStart() => Step("remove task");
  public void AddEventSource() => Step("add source");
  public void RemoveEventSource() => Step("remove source");

  void IReaderUser.SetPassword(string password)
  {
    Step("user password");
    UserPassword = password;
  }

  void IReaderService.SetPassword(string password)
  {
    Step("service password");
    ServicePassword = password;
  }

  public void Start()
  {
    Step("start");
    IsRunning = true;
    OnStart();
  }

  public void Stop()
  {
    Step("stop");
    IsRunning = false;
  }

  public async Task SignInAsync(string password, CancellationToken cancellationToken)
  {
    Step("window");
    await OnSignIn(cancellationToken);
  }
}
