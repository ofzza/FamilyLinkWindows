using System.Runtime.InteropServices;

namespace FamilyLinkWindows.ChildApp;

/// <summary>The switch in the volume control of Windows, for the whole PC. Nothing switches the sound on again.</summary>
internal static class Sound
{
  private const int Output = 0;
  private const int Active = 1;
  private const int AllContexts = 23;

  /// <returns>The exit code: 0 when every output is muted, or there is none.</returns>
  public static int MuteAll()
  {
    try
    {
      var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
      Marshal.ThrowExceptionForHR(devices.EnumAudioEndpoints(Output, Active, out var found));
      Marshal.ThrowExceptionForHR(found.GetCount(out var count));
      var code = 0;
      for (var i = 0; i < count; i++)
      {
        code = TryMute(found, i) ? code : 1;
      }
      return code;
    }
    catch (COMException)
    {
      return 1;
    }
  }

  /// <summary>One output that fails, such as headphones that were just switched off, must not keep the others on.</summary>
  private static bool TryMute(IMMDeviceCollection devices, int index)
  {
    try
    {
      Marshal.ThrowExceptionForHR(devices.Item(index, out var device));
      var id = typeof(IAudioEndpointVolume).GUID;
      Marshal.ThrowExceptionForHR(device.Activate(ref id, AllContexts, IntPtr.Zero, out var volume));
      Marshal.ThrowExceptionForHR(((IAudioEndpointVolume)volume).SetMute(true, IntPtr.Zero));
      return true;
    }
    catch (COMException)
    {
      return false;
    }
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
