using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
#if HAVE_WINRT
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using Windows.Media.Control;
using Windows.Storage.Streams;
#endif

namespace WinHaBridge
{
    internal sealed class MediaSnapshot
    {
        public string State;
        public string Title;
        public string Artist;
        public string AlbumTitle;
        public string AlbumArtist;
        public int DurationSec;
        public int PositionSec;
        public int Volume;
        public bool Muted;
        public string TrackKey;
        public byte[] ThumbnailBytes;
        public string ThumbnailHash;

        public MediaSnapshot()
        {
            State = "idle";
            Title = "";
            Artist = "";
            AlbumTitle = "";
            AlbumArtist = "";
            TrackKey = "";
            ThumbnailHash = "";
        }
    }

    internal static class SystemHostBridge
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetDriveTypeW(string lpRootPathName);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder text, int count);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const byte VK_VOLUME_MUTE = 0xAD;
        private const byte VK_MEDIA_NEXT_TRACK = 0xB0;
        private const byte VK_MEDIA_PREV_TRACK = 0xB1;
        private const byte VK_MEDIA_STOP = 0xB2;
        private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;

        private static readonly object _cpuLock = new object();
        private static bool _cpuHasBaseline;
        private static ulong _prevIdle;
        private static ulong _prevKernel;
        private static ulong _prevUser;
        private static int _lastCpuPct;

        private static readonly object _netLock = new object();
        private static string _prevNicId = "";
        private static long _prevBytesRx;
        private static long _prevBytesTx;
        private static DateTime _prevNetTime = DateTime.MinValue;

        private static readonly string _bootIsoUtc = ComputeBootIsoUtc();
        private static int _cachedWmiClockMhz = 0;
        private static DateTime _lastWmiClockRead = DateTime.MinValue;
#if HAVE_WINRT
        private static GlobalSystemMediaTransportControlsSessionManager _smtcManager;
#endif

        private static ulong FileTimeToUInt64(FILETIME ft)
        {
            return (((ulong)ft.dwHighDateTime) << 32) | ft.dwLowDateTime;
        }

        public static int GetCpuLoadPercent()
        {
            lock (_cpuLock)
            {
                FILETIME idleFt, kernelFt, userFt;
                if (!GetSystemTimes(out idleFt, out kernelFt, out userFt)) return _lastCpuPct;
                ulong idle = FileTimeToUInt64(idleFt);
                ulong kernel = FileTimeToUInt64(kernelFt);
                ulong user = FileTimeToUInt64(userFt);
                if (!_cpuHasBaseline)
                {
                    _prevIdle = idle;
                    _prevKernel = kernel;
                    _prevUser = user;
                    _cpuHasBaseline = true;
                    return 0;
                }
                ulong dIdle = idle >= _prevIdle ? idle - _prevIdle : 0;
                ulong dKernel = kernel >= _prevKernel ? kernel - _prevKernel : 0;
                ulong dUser = user >= _prevUser ? user - _prevUser : 0;
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;

                ulong total = dKernel + dUser;
                if (total == 0) return _lastCpuPct;
                ulong busy = total >= dIdle ? total - dIdle : 0;
                int pct = (int)Math.Round(busy * 100.0 / total);
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                _lastCpuPct = pct;
                return pct;
            }
        }

        public static double GetMemoryUsagePercent()
        {
            try
            {
                MEMORYSTATUSEX st = new MEMORYSTATUSEX();
                st.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (!GlobalMemoryStatusEx(ref st) || st.ullTotalPhys == 0) return 0.0;
                double used = (double)(st.ullTotalPhys - st.ullAvailPhys);
                return Math.Round(used * 100.0 / (double)st.ullTotalPhys, 2);
            }
            catch
            {
                return 0.0;
            }
        }

        public static string GetActiveWindowTitle()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return "Desktop";
                StringBuilder sb = new StringBuilder(512);
                int len = GetWindowTextW(hwnd, sb, sb.Capacity);
                if (len <= 0) return "Desktop";
                string t = sb.ToString().Trim();
                return string.IsNullOrEmpty(t) ? "Desktop" : t;
            }
            catch
            {
                return "Desktop";
            }
        }

        private static string ComputeBootIsoUtc()
        {
            try
            {
                ulong ms = GetTickCount64();
                DateTime boot = DateTime.UtcNow - TimeSpan.FromMilliseconds((double)ms);
                return boot.ToString("yyyy-MM-ddTHH:mm:ss+00:00", CultureInfo.InvariantCulture);
            }
            catch
            {
                return DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss+00:00", CultureInfo.InvariantCulture);
            }
        }

        public static string GetLastBootIsoUtc()
        {
            return _bootIsoUtc;
        }

        public static int GetBatteryPercent()
        {
            try
            {
                float frac = SystemInformation.PowerStatus.BatteryLifePercent;
                if (float.IsNaN(frac) || frac > 1.0f) return 100;
                int pct = (int)Math.Round(frac * 100.0f);
                if (pct < 0) pct = 0;
                if (pct > 100) pct = 100;
                return pct;
            }
            catch
            {
                return 0;
            }
        }

        public static bool HasBattery()
        {
            try
            {
                BatteryChargeStatus st = SystemInformation.PowerStatus.BatteryChargeStatus;
                return (st & BatteryChargeStatus.NoSystemBattery) == 0;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsVirtualNic(NetworkInterface nic)
        {
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) return true;
            string combo = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
            return combo.Contains("vmware") || combo.Contains("vmnet") || combo.Contains("virtual") ||
                   combo.Contains("vethernet") || combo.Contains("bluetooth") || combo.Contains("radmin") ||
                   combo.Contains("zerotier") || combo.Contains("tailscale") || combo.Contains("tap-") ||
                   combo.Contains("teredo") || combo.Contains("loopback") || combo.Contains("npcap");
        }

        public static NetworkInterface ResolveActiveNic(string configuredGuid)
        {
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                string want = (configuredGuid ?? "").Trim().Trim('{', '}').ToLowerInvariant();
                if (!string.IsNullOrEmpty(want) && want != "auto")
                {
                    for (int i = 0; i < nics.Length; i++)
                    {
                        string id = (nics[i].Id ?? "").Trim().Trim('{', '}').ToLowerInvariant();
                        if (id == want) return nics[i];
                    }
                }

                // Prefer Up physical Ethernet, then Up physical Wi-Fi, then any Up non-loopback
                NetworkInterface bestWifi = null;
                NetworkInterface bestAny = null;
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface n = nics[i];
                    if (n.OperationalStatus != OperationalStatus.Up) continue;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (bestAny == null) bestAny = n;
                    if (IsVirtualNic(n)) continue;
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ||
                        n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                    {
                        return n;
                    }
                    if (n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && bestWifi == null)
                    {
                        bestWifi = n;
                    }
                }
                if (bestWifi != null) return bestWifi;
                return bestAny;
            }
            catch
            {
                return null;
            }
        }

        public static void GetNetworkStatusAndSpeed(string configuredGuid, out string status, out double downKBps, out double upKBps, out string nicName)
        {
            status = "Down";
            downKBps = 0.0;
            upKBps = 0.0;
            nicName = "";
            NetworkInterface nic = ResolveActiveNic(configuredGuid);
            if (nic == null) return;

            nicName = nic.Name ?? "";
            status = nic.OperationalStatus == OperationalStatus.Up ? "Up" : "Down";
            if (status != "Up") return;

            try
            {
                IPv4InterfaceStatistics st = nic.GetIPv4Statistics();
                long rx = st.BytesReceived;
                long tx = st.BytesSent;
                DateTime now = DateTime.UtcNow;
                lock (_netLock)
                {
                    if (_prevNicId == nic.Id && _prevNetTime != DateTime.MinValue)
                    {
                        double sec = (now - _prevNetTime).TotalSeconds;
                        if (sec >= 0.3)
                        {
                            long dRx = rx >= _prevBytesRx ? rx - _prevBytesRx : 0;
                            long dTx = tx >= _prevBytesTx ? tx - _prevBytesTx : 0;
                            downKBps = Math.Round((dRx / sec) / 1024.0, 1);
                            upKBps = Math.Round((dTx / sec) / 1024.0, 1);
                        }
                    }
                    _prevNicId = nic.Id;
                    _prevBytesRx = rx;
                    _prevBytesTx = tx;
                    _prevNetTime = now;
                }
            }
            catch { }
        }

        public static List<string> ListSafeLocalDriveLetters()
        {
            List<string> res = new List<string>();
            for (char c = 'C'; c <= 'Z'; c++)
            {
                string root = c + ":\\";
                try
                {
                    if (GetDriveTypeW(root) != 3) continue; // DRIVE_FIXED only
                    DriveInfo di = new DriveInfo(c.ToString());
                    if (!di.IsReady) continue;
                    string lbl = (di.VolumeLabel ?? "").ToLowerInvariant();
                    if (lbl.Contains("google drive") || lbl.Contains("raidrive") || lbl.Contains("onedrive")) continue;
                    res.Add(c.ToString());
                }
                catch { }
            }
            if (res.Count == 0) res.Add("C");
            return res;
        }

        public static int GetCpuClockMhz(List<LhmEntry> lhmEntries)
        {
            try
            {
                if (lhmEntries != null)
                {
                    double sum = 0.0;
                    int cnt = 0;
                    for (int i = 0; i < lhmEntries.Count; i++)
                    {
                        LhmEntry e = lhmEntries[i];
                        if (string.Equals(e.Group, "Clocks", StringComparison.OrdinalIgnoreCase) &&
                            e.Name != null && e.Name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase) &&
                            e.NumericValue.HasValue && e.NumericValue.Value > 100.0)
                        {
                            sum += e.NumericValue.Value;
                            cnt++;
                        }
                    }
                    if (cnt > 0) return (int)Math.Round(sum / cnt);
                }
            }
            catch { }

            if (_cachedWmiClockMhz > 0 && (DateTime.UtcNow - _lastWmiClockRead).TotalSeconds < 60) return _cachedWmiClockMhz;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT CurrentClockSpeed FROM Win32_Processor"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        object v = mo["CurrentClockSpeed"];
                        if (v != null)
                        {
                            _cachedWmiClockMhz = Convert.ToInt32(v);
                            _lastWmiClockRead = DateTime.UtcNow;
                            return _cachedWmiClockMhz;
                        }
                    }
                }
            }
            catch { }
            return _cachedWmiClockMhz > 0 ? _cachedWmiClockMhz : 0;
        }

        public static void TapVirtualKey(byte vk)
        {
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        // ---- CoreAudio COM Interop ----
        private enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
        private enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorComObject { }

        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IntPtr ppDevices);
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
            int GetDevice(string pwstrId, out IMMDevice ppDevice);
            int RegisterEndpointNotificationCallback(IntPtr pClient);
            int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
            int OpenPropertyStore(int stgmAccess, out IntPtr ppProperties);
            int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
            int GetState(out int pdwState);
        }

        [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr pNotify);
            int UnregisterControlChangeNotify(IntPtr pNotify);
            int GetChannelCount(out int pnChannelCount);
            int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
            int SetMasterVolumeLevelScalar(float fLevel, ref Guid pguidEventContext);
            int GetMasterVolumeLevel(out float pfLevelDB);
            int GetMasterVolumeLevelScalar(out float pfLevel);
            int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
            int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
            int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
            int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid pguidEventContext);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        }

        private static IAudioEndpointVolume GetDefaultEndpointVolume(out object devEnumObj, out IMMDevice devObj)
        {
            devEnumObj = null;
            devObj = null;
            IMMDeviceEnumerator en = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            devEnumObj = en;
            int hr = en.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out devObj);
            if (hr != 0 || devObj == null) return null;
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object volObj;
            hr = devObj.Activate(ref iid, 23, IntPtr.Zero, out volObj);
            if (hr != 0 || volObj == null) return null;
            return (IAudioEndpointVolume)volObj;
        }

        private static void ReleaseCom(object o)
        {
            try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch { }
        }

        public static bool GetAudioStatus(out int volume0To100, out bool muted)
        {
            volume0To100 = 0;
            muted = false;
            object devEnum = null;
            IMMDevice dev = null;
            IAudioEndpointVolume vol = null;
            try
            {
                vol = GetDefaultEndpointVolume(out devEnum, out dev);
                if (vol == null) return false;
                float scalar;
                if (vol.GetMasterVolumeLevelScalar(out scalar) == 0)
                {
                    int v = (int)Math.Round(scalar * 100.0f);
                    if (v < 0) v = 0;
                    if (v > 100) v = 100;
                    volume0To100 = v;
                }
                bool m;
                if (vol.GetMute(out m) == 0) muted = m;
                return true;
            }
            catch { return false; }
            finally
            {
                ReleaseCom(vol);
                ReleaseCom(dev);
                ReleaseCom(devEnum);
            }
        }

        public static bool SetAudioVolume(int volume0To100)
        {
            if (volume0To100 < 0) volume0To100 = 0;
            if (volume0To100 > 100) volume0To100 = 100;
            object devEnum = null;
            IMMDevice dev = null;
            IAudioEndpointVolume vol = null;
            try
            {
                vol = GetDefaultEndpointVolume(out devEnum, out dev);
                if (vol == null) return false;
                Guid ctx = Guid.Empty;
                return vol.SetMasterVolumeLevelScalar(volume0To100 / 100.0f, ref ctx) == 0;
            }
            catch { return false; }
            finally
            {
                ReleaseCom(vol);
                ReleaseCom(dev);
                ReleaseCom(devEnum);
            }
        }

        public static bool SetAudioMute(bool muted)
        {
            object devEnum = null;
            IMMDevice dev = null;
            IAudioEndpointVolume vol = null;
            try
            {
                vol = GetDefaultEndpointVolume(out devEnum, out dev);
                if (vol == null) return false;
                Guid ctx = Guid.Empty;
                return vol.SetMute(muted, ref ctx) == 0;
            }
            catch { return false; }
            finally
            {
                ReleaseCom(vol);
                ReleaseCom(dev);
                ReleaseCom(devEnum);
            }
        }

        public static void ToggleAudioMute()
        {
            int v;
            bool m;
            if (GetAudioStatus(out v, out m))
            {
                if (SetAudioMute(!m)) return;
            }
            TapVirtualKey(VK_VOLUME_MUTE);
        }

        public static void StepAudioVolume(int delta)
        {
            int v;
            bool m;
            if (GetAudioStatus(out v, out m)) SetAudioVolume(v + delta);
        }

#if HAVE_WINRT
        private static GlobalSystemMediaTransportControlsSession GetCurrentSession()
        {
            try
            {
                if (_smtcManager == null)
                {
                    _smtcManager = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().GetAwaiter().GetResult();
                }
                if (_smtcManager == null) return null;
                return _smtcManager.GetCurrentSession();
            }
            catch
            {
                _smtcManager = null;
                return null;
            }
        }
#endif

        public static MediaSnapshot ReadMediaSnapshot(string prevTrackKey)
        {
            MediaSnapshot snap = new MediaSnapshot();
            int vol;
            bool muted;
            if (GetAudioStatus(out vol, out muted))
            {
                snap.Volume = vol;
                snap.Muted = muted;
            }
#if HAVE_WINRT
            try
            {
                GlobalSystemMediaTransportControlsSession sess = GetCurrentSession();
                if (sess == null) { snap.State = "idle"; return snap; }

                GlobalSystemMediaTransportControlsSessionPlaybackInfo pb = sess.GetPlaybackInfo();
                if (pb != null)
                {
                    switch (pb.PlaybackStatus)
                    {
                        case GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing: snap.State = "playing"; break;
                        case GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused: snap.State = "paused"; break;
                        default: snap.State = "idle"; break;
                    }
                }

                GlobalSystemMediaTransportControlsSessionMediaProperties props = sess.TryGetMediaPropertiesAsync().AsTask().GetAwaiter().GetResult();
                if (props != null)
                {
                    snap.Title = props.Title ?? "";
                    snap.Artist = props.Artist ?? "";
                    snap.AlbumTitle = props.AlbumTitle ?? "";
                    snap.AlbumArtist = props.AlbumArtist ?? "";
                    snap.TrackKey = snap.Title + "|" + snap.Artist + "|" + snap.AlbumTitle;

                    if (snap.TrackKey != (prevTrackKey ?? "") && props.Thumbnail != null)
                    {
                        try
                        {
                            using (IRandomAccessStreamWithContentType rs = props.Thumbnail.OpenReadAsync().AsTask().GetAwaiter().GetResult())
                            using (Stream st = rs.AsStreamForRead())
                            using (MemoryStream ms = new MemoryStream())
                            {
                                byte[] buf = new byte[8192];
                                int read;
                                while ((read = st.Read(buf, 0, buf.Length)) > 0)
                                {
                                    if (ms.Length + read > 524288) break;
                                    ms.Write(buf, 0, read);
                                }
                                if (ms.Length > 0)
                                {
                                    byte[] img = ms.ToArray();
                                    snap.ThumbnailBytes = img;
                                    using (SHA1 sha = SHA1.Create())
                                    {
                                        byte[] h = sha.ComputeHash(img);
                                        StringBuilder hs = new StringBuilder(h.Length * 2);
                                        for (int i = 0; i < h.Length; i++) hs.Append(h[i].ToString("x2"));
                                        snap.ThumbnailHash = hs.ToString();
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }

                GlobalSystemMediaTransportControlsSessionTimelineProperties tl = sess.GetTimelineProperties();
                if (tl != null)
                {
                    snap.DurationSec = (int)Math.Max(0, (tl.EndTime - tl.StartTime).TotalSeconds);
                    snap.PositionSec = (int)Math.Max(0, (tl.Position - tl.StartTime).TotalSeconds);
                }
            }
            catch { _smtcManager = null; }
#endif
            return snap;
        }

        public static string HandleMediaCommand(string cmd, object data)
        {
            string c = (cmd ?? "").Trim().ToLowerInvariant();
            if (c == "setvolume")
            {
                if (data != null)
                {
                    int v = Convert.ToInt32(Math.Round(Convert.ToDouble(data, CultureInfo.InvariantCulture)));
                    SetAudioVolume(v);
                    return "音量设为 " + v + "%";
                }
                return "缺少音量参数";
            }
            if (c == "volumeup") { StepAudioVolume(5); return "音量 +5%"; }
            if (c == "volumedown") { StepAudioVolume(-5); return "音量 -5%"; }
            if (c == "mute")
            {
                if (data == null) ToggleAudioMute();
                else SetAudioMute(Convert.ToBoolean(data));
                return "静音状态已更新";
            }

#if HAVE_WINRT
            GlobalSystemMediaTransportControlsSession sess = GetCurrentSession();
            try
            {
                if (c == "play")
                {
                    if (sess != null && sess.TryPlayAsync().AsTask().GetAwaiter().GetResult()) return "播放";
                    TapVirtualKey(VK_MEDIA_PLAY_PAUSE);
                    return "播放 (媒体键)";
                }
                if (c == "pause")
                {
                    if (sess != null && sess.TryPauseAsync().AsTask().GetAwaiter().GetResult()) return "暂停";
                    TapVirtualKey(VK_MEDIA_PLAY_PAUSE);
                    return "暂停 (媒体键)";
                }
                if (c == "stop")
                {
                    if (sess != null && sess.TryStopAsync().AsTask().GetAwaiter().GetResult()) return "停止";
                    TapVirtualKey(VK_MEDIA_STOP);
                    return "停止 (媒体键)";
                }
                if (c == "next")
                {
                    if (sess != null && sess.TrySkipNextAsync().AsTask().GetAwaiter().GetResult()) return "下一首";
                    TapVirtualKey(VK_MEDIA_NEXT_TRACK);
                    return "下一首 (媒体键)";
                }
                if (c == "previous")
                {
                    if (sess != null && sess.TrySkipPreviousAsync().AsTask().GetAwaiter().GetResult()) return "上一首";
                    TapVirtualKey(VK_MEDIA_PREV_TRACK);
                    return "上一首 (媒体键)";
                }
                if (c == "seek" && sess != null && data != null)
                {
                    double sec = Convert.ToDouble(data, CultureInfo.InvariantCulture);
                    long ticks = TimeSpan.FromSeconds(Math.Max(0, sec)).Ticks;
                    sess.TryChangePlaybackPositionAsync(ticks).AsTask().GetAwaiter().GetResult();
                    return "跳转至 " + (int)sec + "s";
                }
            }
            catch (Exception ex) { return "媒体控制异常: " + ex.Message; }
#else
            if (c == "play" || c == "pause") { TapVirtualKey(VK_MEDIA_PLAY_PAUSE); return c; }
            if (c == "stop") { TapVirtualKey(VK_MEDIA_STOP); return c; }
            if (c == "next") { TapVirtualKey(VK_MEDIA_NEXT_TRACK); return c; }
            if (c == "previous") { TapVirtualKey(VK_MEDIA_PREV_TRACK); return c; }
#endif
            return "未处理的媒体指令: " + c;
        }
    }
}
