using System;
using System.Runtime.InteropServices;

namespace AudioQuickWidget
{
    [ComImport]
    [Guid("87EEA379-337E-4F5F-990E-88A53E5D4AC9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPolicyConfig
    {
        [PreserveSig]
        int GetMixFormat(string pszDeviceName, IntPtr ppFormat);

        [PreserveSig]
        int GetDeviceFormat(string pszDeviceName, int bDefault, IntPtr ppFormat);

        [PreserveSig]
        int ResetDeviceFormat(string pszDeviceName);

        [PreserveSig]
        int SetDeviceFormat(string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);

        [PreserveSig]
        int GetProcessingPeriod(string pszDeviceName, int bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);

        [PreserveSig]
        int SetProcessingPeriod(string pszDeviceName, IntPtr pmftPeriod);

        [PreserveSig]
        int GetShareMode(string pszDeviceName, IntPtr pShareMode);

        [PreserveSig]
        int SetShareMode(string pszDeviceName, IntPtr shareMode);

        [PreserveSig]
        int GetPropertyValue(string pszDeviceName, ref PropertyKey pKey, IntPtr pv);

        [PreserveSig]
        int SetPropertyValue(string pszDeviceName, ref PropertyKey pKey, IntPtr pv);

        [PreserveSig]
        int SetDefaultEndpoint(string pszDeviceName, int role);

        [PreserveSig]
        int SetEndpointVisibility(string pszDeviceName, int bVisible);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid fmtid;
        public int pid;
    }

    [ComImport]
    [Guid("87EEA379-337E-4F5F-990E-88A53E5D4AC9")]
    public class PolicyConfigClient
    {
    }

    public static class AudioDeviceSwitcher
    {
        public static bool SetDefaultEndpoint(string devId)
        {
            try
            {
                var policyConfig = (IPolicyConfig)new PolicyConfigClient();
                // 0: Console, 1: Multimedia, 2: Communications
                policyConfig.SetDefaultEndpoint(devId, 0);
                policyConfig.SetDefaultEndpoint(devId, 1);
                policyConfig.SetDefaultEndpoint(devId, 2);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
