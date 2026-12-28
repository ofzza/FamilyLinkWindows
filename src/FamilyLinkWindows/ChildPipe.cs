using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Channels;
using FamilyLinkWindows.Messages;

namespace FamilyLinkWindows;

/// <summary>The connection to one child's app, which can only read from it.</summary>
[SupportedOSPlatform("windows")]
internal sealed class ChildPipe : IDisposable
{
  private readonly NamedPipeServerStream _stream;
  private readonly CancellationTokenSource _ended = new();

  /// <summary>Only the latest state counts, so an app that does not read never fills this up or keeps the decider waiting.</summary>
  private readonly Channel<ChildState> _latest = Channel.CreateBounded<ChildState>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });

  /// <summary>Nobody can guess it, and open one of the same name before.</summary>
  public string Name { get; } = $"FamilyLinkWindows-{Guid.NewGuid():N}";

  /// <param name="account">Who can read from it, by the security identifier.</param>
  public ChildPipe(string account)
  {
    _stream = NamedPipeServerStreamAcl.Create(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
      PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 4096, Protect(account));
    _ = WriteAsync();
  }

  /// <summary>Whoever is not listed has no access.</summary>
  internal static PipeSecurity Protect(string account)
  {
    var security = new PipeSecurity();
    using var me = WindowsIdentity.GetCurrent();
    security.AddAccessRule(new(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
    security.AddAccessRule(new(me.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
    security.AddAccessRule(new(new SecurityIdentifier(account), PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
    return security;
  }

  public void Send(ChildState state) => _latest.Writer.TryWrite(state);

  public void Dispose()
  {
    _ended.Cancel();
    _stream.Dispose();
  }

  private async Task WriteAsync()
  {
    try
    {
      await _stream.WaitForConnectionAsync(_ended.Token);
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
