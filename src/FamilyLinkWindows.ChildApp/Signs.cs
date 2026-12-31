using System.Runtime.InteropServices;
using Windows.Media.Control;

namespace FamilyLinkWindows.ChildApp;

/// <summary>
/// What tells that somebody is at the PC. A sign that Windows cannot read is missing, and the others still count.
/// </summary>
internal sealed class Signs
{
  private GlobalSystemMediaTransportControlsSessionManager? _media;

  /// <summary>The time since Windows was started, which <see cref="LastInput"/> uses too.</summary>
  public static TimeSpan Now => TimeSpan.FromMilliseconds(Environment.TickCount64);

  /// <summary>When the mouse or the keyboard was last used in this session.</summary>
  public static TimeSpan LastInput()
  {
    var info = new LastInputInfo { Size = Marshal.SizeOf<LastInputInfo>() };
    // Windows only keeps the lower half of the time, which starts again after 49 days.
    return GetLastInputInfo(ref info) ? Now - TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount64 - info.Time)) : TimeSpan.Zero;
  }

  public async Task<bool> IsPlayingAsync() => Sound.IsPlaying() || await IsMediaPlayingAsync();

  /// <summary>Whether a program tells Windows that it plays something, also without a sound.</summary>
  private async Task<bool> IsMediaPlayingAsync()
  {
    try
    {
      _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
      return _media.GetSessions().Any(s => s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
    }
    // Errors of this part of Windows arrive as all kinds of exceptions. Some editions of it do not have it at all.
    catch (Exception)
    {
      _media = null;
      return false;
    }
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct LastInputInfo
  {
    public int Size;
    public uint Time;
  }

  [DllImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
