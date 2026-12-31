using System.Runtime.InteropServices;

namespace FamilyLinkWindows.ChildApp;

/// <summary>The sound of the whole PC. It can be muted, and nothing switches it on again.</summary>
internal static class Sound
{
  private const int Output = 0;
  private const int Active = 1;
  private const int AllContexts = 23;

  /// <summary>Quieter than anything that somebody could hear.</summary>
  private const float Silence = 0.0001f;

  /// <returns>The exit code: 0 when every output is muted, or there is none.</returns>
  public static int MuteAll()
  {
    var code = 0;
    return ForEachOutput(device => Marshal.ThrowExceptionForHR(Activate<IAudioEndpointVolume>(device).SetMute(true, IntPtr.Zero)), () => code = 1) ? code : 1;
  }

  /// <summary>Whether there is a sound at this moment, also when the PC is muted.</summary>
  public static bool IsPlaying()
  {
    var isPlaying = false;
    ForEachOutput(device =>
    {
      Marshal.ThrowExceptionForHR(Activate<IAudioMeterInformation>(device).GetPeakValue(out var peak));
      isPlaying |= peak > Silence;
    }, () => { });
    return isPlaying;
  }

  /// <param name="work">What to do with each output that is connected.</param>
  /// <param name="onFailure">Called for one that fails, such as headphones that were just switched off. The others still have their turn.</param>
  /// <returns><see langword="false"/> when Windows does not even list them.</returns>
  private static bool ForEachOutput(Action<IMMDevice> work, Action onFailure)
  {
    try
    {
      var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
      Marshal.ThrowExceptionForHR(devices.EnumAudioEndpoints(Output, Active, out var found));
      Marshal.ThrowExceptionForHR(found.GetCount(out var count));
      for (var i = 0; i < count; i++)
      {
        try
        {
          Marshal.ThrowExceptionForHR(found.Item(i, out var device));
          work(device);
        }
        catch (COMException)
        {
          onFailure();
        }
      }
      return true;
    }
    catch (COMException)
    {
      return false;
    }
  }

  private static T Activate<T>(IMMDevice device)
  {
    var id = typeof(T).GUID;
    Marshal.ThrowExceptionForHR(device.Activate(ref id, AllContexts, IntPtr.Zero, out var result));
    return (T)result;
  }

  [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
  private class MMDeviceEnumerator;

  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IMMDeviceEnumerator
  {
    [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection devices);
  }

  [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IMMDeviceCollection
  {
    [PreserveSig] int GetCount(out int count);
    [PreserveSig] int Item(int index, out IMMDevice device);
  }

  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IMMDevice
  {
    [PreserveSig] int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
  }

  // Only the first one is used.
  [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IAudioMeterInformation
  {
    [PreserveSig] int GetPeakValue(out float peak);
  }

  // Only the last one is used, but the order counts.
  [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IAudioEndpointVolume
  {
    [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
    [PreserveSig] int GetChannelCount(out int count);
    [PreserveSig] int SetMasterVolumeLevel(float level, IntPtr context);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
    [PreserveSig] int GetMasterVolumeLevel(out float level);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, IntPtr context);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
  }
}
