using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Channels;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>The connection to one app. All that a child's app can say is whether somebody is at the PC, and a parent's app says nothing.</summary>
[SupportedOSPlatform("windows")]
internal sealed class AppPipe : IDisposable
{
  private readonly NamedPipeServerStream _stream;
  private readonly CancellationTokenSource _ended = new();

  /// <summary>Only the latest state counts, so an app that does not read never fills this up or keeps the decider waiting.</summary>
  private readonly Channel<IAppState> _latest = Channel.CreateBounded<IAppState>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });

  /// <summary>What the child can do with it, which does not include opening another one of the same name.</summary>
  internal const PipeAccessRights ChildRights = PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize;

  /// <summary>A parent's app only reads. Changes need the approval of Windows, which this connection could get around.</summary>
  internal const PipeAccessRights ParentRights = PipeAccessRights.Read | PipeAccessRights.Synchronize;

  /// <summary>More than enough for what the app sends between two looks.</summary>
  private const int ReceiveSize = 64;

  /// <summary>An app that sends all the time has to wait, instead of keeping the decider busy.</summary>
  private static readonly TimeSpan ReadEvery = TimeSpan.FromMilliseconds(500);

  public AwayReport Report { get; } = new(TimeProvider.System);

  /// <summary>Nobody can guess it, and open one of the same name before.</summary>
  public string Name { get; } = $"FamilyLinkWindows-{Guid.NewGuid():N}";

  /// <param name="account">Who can use it, by the security identifier.</param>
  /// <param name="kind">Which app, as each may do something else.</param>
  public AppPipe(string account, AppKind kind)
  {
    _stream = NamedPipeServerStreamAcl.Create(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
      PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, ReceiveSize, 4096, Protect(account, kind));
    _ = ConnectAsync();
  }

  /// <summary>Whoever is not listed has no access.</summary>
  internal static PipeSecurity Protect(string account, AppKind kind)
  {
    var security = new PipeSecurity();
    using var me = WindowsIdentity.GetCurrent();
    security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
    security.AddAccessRule(new(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
    security.AddAccessRule(new(new SecurityIdentifier(account), kind == AppKind.Parent ? ParentRights : ChildRights, AccessControlType.Allow));
    return security;
  }

  public void Send(IAppState state) => _latest.Writer.TryWrite(state);

  public void Dispose()
  {
    _ended.Cancel();
    _stream.Dispose();
  }

  private async Task ConnectAsync()
  {
    try
    {
      await _stream.WaitForConnectionAsync(_ended.Token);
      await Task.WhenAll(WriteAsync(), ReadAsync());
    }
    catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
    {
      // It was closed before anybody came.
    }
  }

  private async Task ReadAsync()
  {
    try
    {
      var received = new byte[ReceiveSize];
      while (await _stream.ReadAsync(received, _ended.Token) is > 0 and var count)
      {
        Report.Receive(received.AsSpan(0, count));
        await Task.Delay(ReadEvery, _ended.Token);
      }
    }
    catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
    {
      // Without reports, the time counts.
    }
  }

  private async Task WriteAsync()
  {
    try
    {
      await foreach (var state in _latest.Reader.ReadAllAsync(_ended.Token))
      {
        await _stream.WriteAsync(Encoding.UTF8.GetBytes(state.ToLine() + "\n"), _ended.Token);
      }
    }
    catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException)
    {
      // The app has ended, or has to. Whoever started it notices.
    }
  }
}
