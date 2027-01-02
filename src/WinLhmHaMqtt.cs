using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace WinLhmHaMqtt
{
    internal sealed class MqttClientMini : IDisposable
    {
        private const int MaxPacketBytes = 1024 * 1024;
        private readonly string _host;
        private readonly int _port;
        private readonly string _user;
        private readonly string _pass;
        private readonly bool _useTls;
        private readonly string _clientId;
        private readonly string _availTopic;
        private TcpClient _tcp;
        private Stream _stream;
        private bool _healthy;
        private DateTime _lastPing = DateTime.UtcNow;

        public Action<string> OnLog;

        public bool IsConnected
        {
            get { return _tcp != null && _tcp.Connected && _stream != null; }
        }

        public MqttClientMini(string host, int port, string user, string pass, bool useTls, string clientId, string availTopic)
        {
            _host = host;
            _port = port;
            _user = user ?? "";
            _pass = pass ?? "";
            _useTls = useTls;
            _clientId = clientId;
            _availTopic = availTopic;
        }

        private static byte[] EncodeUtf8String(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s ?? "");
            byte[] outBuf = new byte[2 + b.Length];
            outBuf[0] = (byte)((b.Length >> 8) & 0xFF);
            outBuf[1] = (byte)(b.Length & 0xFF);
            Buffer.BlockCopy(b, 0, outBuf, 2, b.Length);
            return outBuf;
        }

        private static void WriteVarLength(MemoryStream ms, int length)
        {
            do
            {
                byte encoded = (byte)(length % 128);
                length /= 128;
                if (length > 0) encoded |= 0x80;
                ms.WriteByte(encoded);
            } while (length > 0);
        }

        private void SendPacket(byte header, byte[] body)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(header);
                WriteVarLength(ms, body.Length);
                if (body.Length > 0) ms.Write(body, 0, body.Length);
                byte[] pkt = ms.ToArray();
                try
                {
                    _stream.Write(pkt, 0, pkt.Length);
                    _stream.Flush();
                }
                catch
                {
                    _healthy = false;
                    throw;
                }
            }
        }

        private static void WriteBytes(MemoryStream ms, byte[] data)
        {
            ms.Write(data, 0, data.Length);
        }

        public void Connect()
        {
            Dispose();
            _tcp = new TcpClient();
            _tcp.SendTimeout = 5000;
            _tcp.ReceiveTimeout = 5000;
            _tcp.Connect(_host, _port);
            Stream raw = _tcp.GetStream();
            if (_useTls)
            {
                var ssl = new SslStream(raw, false);
                ssl.AuthenticateAsClient(_host);
                _stream = ssl;
            }
            else
            {
                _stream = raw;
            }

            using (var body = new MemoryStream())
            {
                WriteBytes(body, EncodeUtf8String("MQTT"));
                body.WriteByte(4); // MQTT 3.1.1

                byte flags = 0x02; // Clean session
                bool hasWill = !string.IsNullOrEmpty(_availTopic);
                bool hasUser = !string.IsNullOrEmpty(_user);
                bool hasPass = hasUser && !string.IsNullOrEmpty(_pass);
                if (hasWill) flags |= 0x04 | 0x20; // Will + Will Retain (QoS 0)
                if (hasUser) flags |= 0x80;
                if (hasPass) flags |= 0x40;
                body.WriteByte(flags);

                // Keep Alive = 60s
                body.WriteByte(0);
                body.WriteByte(60);

                WriteBytes(body, EncodeUtf8String(_clientId));
                if (hasWill)
                {
                    WriteBytes(body, EncodeUtf8String(_availTopic));
                    WriteBytes(body, EncodeUtf8String("offline"));
                }
                if (hasUser) WriteBytes(body, EncodeUtf8String(_user));
                if (hasPass) WriteBytes(body, EncodeUtf8String(_pass));

                SendPacket(0x10, body.ToArray());
            }

            byte[] ack = new byte[4];
            int got = 0;
            while (got < 4)
            {
                int r = _stream.Read(ack, got, 4 - got);
                if (r <= 0) throw new IOException("MQTT CONNACK EOF");
                got += r;
            }
            if (ack[0] != 0x20 || ack[1] != 0x02 || ack[3] != 0x00)
            {
                _healthy = false;
                throw new IOException("MQTT CONNECT rejected rc=" + ack[3] + " remLen=" + ack[1]);
            }
            _healthy = true;
            _lastPing = DateTime.UtcNow;
        }

        public void Publish(string topic, string payload, bool retain)
        {
            byte header = (byte)(0x30 | (retain ? 0x01 : 0x00));
            using (var body = new MemoryStream())
            {
                WriteBytes(body, EncodeUtf8String(topic));
                WriteBytes(body, Encoding.UTF8.GetBytes(payload ?? ""));
                SendPacket(header, body.ToArray());
            }
            _lastPing = DateTime.UtcNow;
        }

        public void Subscribe(string topicFilter)
        {
            using (var body = new MemoryStream())
            {
                body.WriteByte(0x00);
                body.WriteByte(0x01); // packet id 1
                WriteBytes(body, EncodeUtf8String(topicFilter));
                body.WriteByte(0x00); // QoS 0
                SendPacket(0x82, body.ToArray());
            }

            int prevReadTo = _stream.ReadTimeout;
            try
            {
                _stream.ReadTimeout = 5000;
                for (int tries = 0; tries < 16; tries++)
                {
                    int hdr = _stream.ReadByte();
                    if (hdr < 0)
                    {
                        _healthy = false;
                        throw new IOException("MQTT SUBACK EOF");
                    }
                    int rem = ReadRemainingLength();
                    if (rem > MaxPacketBytes)
                    {
                        _healthy = false;
                        throw new IOException("MQTT packet too large: " + rem);
                    }
                    byte[] resp = rem > 0 ? ReadExact(rem) : new byte[0];
                    if ((hdr & 0xF0) == 0x90)
                    {
                        if (resp.Length < 3 || resp[0] != 0x00 || resp[1] != 0x01)
                        {
                            _healthy = false;
                            throw new IOException("MQTT malformed SUBACK");
                        }
                        if (resp[2] == 0x80)
                        {
                            _healthy = false;
                            throw new IOException("MQTT SUBSCRIBE rejected for " + topicFilter);
                        }
                        _lastPing = DateTime.UtcNow;
                        return;
                    }
                }
                _healthy = false;
                throw new IOException("MQTT SUBACK not received");
            }
            catch
            {
                _healthy = false;
                throw;
            }
            finally
            {
                try { if (_stream != null) _stream.ReadTimeout = prevReadTo; } catch { }
            }
        }

        private byte[] ReadExact(int n)
        {
            byte[] buf = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = _stream.Read(buf, got, n - got);
                if (r <= 0)
                {
                    _healthy = false;
                    throw new IOException("MQTT EOF");
                }
                got += r;
            }
            return buf;
        }

        private int ReadRemainingLength()
        {
            int multiplier = 1;
            int value = 0;
            for (int i = 0; i < 4; i++)
            {
                int b = _stream.ReadByte();
                if (b < 0)
                {
                    _healthy = false;
                    throw new IOException("MQTT EOF");
                }
                value += (b & 127) * multiplier;
                if ((b & 128) == 0) return value;
                multiplier *= 128;
            }
            _healthy = false;
            throw new IOException("MQTT malformed remaining length");
        }

        public void PollIncoming(int timeoutMs, Action<string, string, bool> onMessage)
        {
            if (_tcp == null || !_tcp.Connected || _stream == null) throw new IOException("MQTT disconnected");
            if (timeoutMs < 1) timeoutMs = 1;

            int header = -1;
            if (!_useTls)
            {
                if (!_tcp.Client.Poll(timeoutMs * 1000, SelectMode.SelectRead))
                {
                    return;
                }
                header = _stream.ReadByte();
                if (header < 0)
                {
                    _healthy = false;
                    throw new IOException("MQTT EOF");
                }
            }
            else
            {
                int prevTimeout = _stream.ReadTimeout;
                try
                {
                    _stream.ReadTimeout = timeoutMs;
                    header = _stream.ReadByte();
                    if (header < 0)
                    {
                        _healthy = false;
                        throw new IOException("MQTT EOF");
                    }
                }
                catch (IOException ex)
                {
                    SocketException se = ex.InnerException as SocketException;
                    if (se != null && se.SocketErrorCode == SocketError.TimedOut)
                    {
                        return;
                    }
                    _healthy = false;
                    throw;
                }
                finally
                {
                    try { if (_stream != null) _stream.ReadTimeout = prevTimeout; } catch { }
                }
            }

            string pubTopic = null;
            string pubPayload = null;
            bool pubRetain = false;
            bool hasPublish = false;

            int prevReadTo = _stream.ReadTimeout;
            try
            {
                _stream.ReadTimeout = 5000;
                int rem = ReadRemainingLength();
                if (rem > MaxPacketBytes)
                {
                    _healthy = false;
                    throw new IOException("MQTT packet too large: " + rem);
                }
                byte[] body = rem > 0 ? ReadExact(rem) : new byte[0];
                int pktType = header & 0xF0;
                if (pktType == 0x30 && body.Length >= 2)
                {
                    int qos = (header >> 1) & 0x03;
                    bool retain = (header & 0x01) != 0;
                    if (qos == 3)
                    {
                        _healthy = false;
                        throw new IOException("MQTT invalid QoS 3");
                    }
                    int topicLen = (body[0] << 8) | body[1];
                    if (2 + topicLen <= body.Length)
                    {
                        string topic = Encoding.UTF8.GetString(body, 2, topicLen);
                        int pos = 2 + topicLen;
                        if (qos > 0)
                        {
                            if (pos + 2 > body.Length) return;
                            byte pidHi = body[pos];
                            byte pidLo = body[pos + 1];
                            pos += 2;
                            if (qos == 2)
                            {
                                if (OnLog != null) OnLog("Ignored unsupported QoS 2 PUBLISH on " + topic);
                                return;
                            }
                            if (qos == 1)
                            {
                                SendPacket(0x40, new[] { pidHi, pidLo });
                            }
                        }
                        pubTopic = topic;
                        pubPayload = pos < body.Length ? Encoding.UTF8.GetString(body, pos, body.Length - pos) : "";
                        pubRetain = retain;
                        hasPublish = true;
                    }
                }
            }
            catch (IOException)
            {
                _healthy = false;
                throw;
            }
            catch (SocketException)
            {
                _healthy = false;
                throw;
            }
            finally
            {
                try { if (_stream != null) _stream.ReadTimeout = prevReadTo; } catch { }
            }

            if (hasPublish && onMessage != null)
            {
                onMessage(pubTopic, pubPayload, pubRetain);
            }
        }

        public void PingIfNeeded()
        {
            if (!IsConnected) throw new IOException("MQTT disconnected");
            if ((DateTime.UtcNow - _lastPing).TotalSeconds >= 40)
            {
                SendPacket(0xC0, new byte[0]);
                _lastPing = DateTime.UtcNow;
            }
        }

        public void Dispose()
        {
            try
            {
                if (_healthy && _stream != null && _tcp != null && _tcp.Connected)
                {
                    if (!string.IsNullOrEmpty(_availTopic))
                    {
                        try { Publish(_availTopic, "offline", true); } catch { }
                    }
                    try { SendPacket(0xE0, new byte[0]); } catch { }
                }
            }
            catch { }
            _healthy = false;
            try { if (_stream != null) _stream.Dispose(); } catch { }
            try { if (_tcp != null) _tcp.Close(); } catch { }
            _stream = null;
            _tcp = null;
        }
    }

    internal sealed class Config
    {
        public string DeviceName;
        public string DeviceId;
        public string BaseTopic;
        public List<string> DeviceIdentifiers = new List<string>();
        public string DiscoveryPrefix = "homeassistant";
        public string Language = "en";
        public int IntervalSeconds = 20;
        public string DriveLetter = "C";
        public string NicName = "auto";
        public bool LhmEnabled = true;
        public string LhmUrl = "http://127.0.0.1:8085/data.json";
        public string HassAgentAppSettings = "";

        public bool CpuLoad = true;
        public bool MemoryUsage = true;
        public bool DiskUsage = true;
        public bool Uptime = true;
        public bool Download = true;
        public bool Upload = true;
        public bool CpuTemp = true;
        public bool CpuPower = false;
        public bool GpuTemp = false;
        public bool GpuLoad = false;

        public bool CtrlSleep = false;
        public bool CtrlRestart = false;
        public bool CtrlShutdown = false;

        public string MqttHost = "";
        public int MqttPort = 1883;
        public string MqttUser = "";
        public string MqttPass = "";
        public bool MqttTls = false;
    }

    internal sealed class LhmMetrics
    {
        public double? CpuTemp;
        public double? CpuPower;
        public double? GpuTemp;
        public double? GpuLoad;
    }

    internal static class Program
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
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

            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll")]
        private static extern ulong GetTickCount64();

        [DllImport("powrprof.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool SetSuspendState(
            [MarshalAs(UnmanagedType.U1)] bool hibernate,
            [MarshalAs(UnmanagedType.U1)] bool forceCritical,
            [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);

        private const long MaxLogBytes = 1048576L;
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        private static readonly Regex NumRegex = new Regex(@"-?\d+(\.\d+)?", RegexOptions.Compiled);
        private static readonly Regex GpuArcRegex = new Regex(@"\barc\b", RegexOptions.Compiled);
        private static readonly Dictionary<string, DateTime> _recentCmds = new Dictionary<string, DateTime>();

        private static string _logPath = "";
        private static PerformanceCounter _cpuCounter;
        private static DateTime _cpuCounterRetryAfter = DateTime.MinValue;
        private static string _prevNicId;
        private static long _prevRx;
        private static long _prevTx;
        private static DateTime _prevNicTs = DateTime.MinValue;

        private static string Slugify(string s)
        {
            string lower = (s ?? "").ToLowerInvariant();
            string clean = Regex.Replace(lower, @"[^a-z0-9]+", "_").Trim('_');
            return string.IsNullOrEmpty(clean) ? "win_pc" : clean;
        }

        private static void Log(string msg)
        {
            if (string.IsNullOrEmpty(_logPath)) return;
            try
            {
                string dir = Path.GetDirectoryName(_logPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(_logPath) && new FileInfo(_logPath).Length >= MaxLogBytes)
                {
                    string backupPath = _logPath + ".1";
                    if (File.Exists(backupPath)) File.Delete(backupPath);
                    File.Move(_logPath, backupPath);
                }
                File.AppendAllText(
                    _logPath,
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg + Environment.NewLine,
                    Utf8NoBom
                );
            }
            catch { }
        }

        private static string GetStr(Dictionary<string, object> d, string key, string def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                string s = Convert.ToString(v).Trim();
                if (s.Length > 0) return s;
            }
            return def;
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v); } catch { }
            }
            return def;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return def;
        }

        private static Config LoadConfig(string path)
        {
            var cfg = new Config();
            if (!File.Exists(path))
            {
                return cfg;
            }

            var root = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
            if (root == null)
            {
                throw new InvalidDataException("Config JSON is empty or null: " + path);
            }
            cfg.DeviceName = GetStr(root, "device_name", "");
            cfg.DeviceId = GetStr(root, "device_id", "").Trim('/').Trim();
            cfg.BaseTopic = GetStr(root, "base_topic", "").Trim('/').Trim();
            cfg.DiscoveryPrefix = GetStr(root, "discovery_prefix", "homeassistant").Trim('/').Trim();
            cfg.Language = GetStr(root, "language", "en").ToLowerInvariant();
            cfg.IntervalSeconds = Math.Max(5, GetInt(root, "interval_seconds", 20));
            cfg.DriveLetter = GetStr(root, "drive_letter", "C").Substring(0, 1).ToUpperInvariant();
            cfg.NicName = GetStr(root, "nic_name", "auto");
            cfg.HassAgentAppSettings = GetStr(root, "hass_agent_appsettings", "");

            object idsObj;
            if (root.TryGetValue("device_identifiers", out idsObj) && idsObj is IEnumerable && !(idsObj is string))
            {
                foreach (object item in (IEnumerable)idsObj)
                {
                    string id = Convert.ToString(item).Trim();
                    if (!string.IsNullOrEmpty(id)) cfg.DeviceIdentifiers.Add(id);
                }
            }

            object lhmObj;
            if (root.TryGetValue("lhm", out lhmObj) && lhmObj is Dictionary<string, object>)
            {
                var lhm = (Dictionary<string, object>)lhmObj;
                cfg.LhmEnabled = GetBool(lhm, "enabled", true);
                cfg.LhmUrl = GetStr(lhm, "url", "http://127.0.0.1:8085/data.json");
            }

            object sObj;
            if (root.TryGetValue("sensors", out sObj) && sObj is Dictionary<string, object>)
            {
                var s = (Dictionary<string, object>)sObj;
                cfg.CpuLoad = GetBool(s, "cpu_load", cfg.CpuLoad);
                cfg.MemoryUsage = GetBool(s, "memory_usage", cfg.MemoryUsage);
                cfg.DiskUsage = GetBool(s, "disk_usage", cfg.DiskUsage);
                cfg.Uptime = GetBool(s, "uptime", cfg.Uptime);
                cfg.Download = GetBool(s, "download", cfg.Download);
                cfg.Upload = GetBool(s, "upload", cfg.Upload);
                cfg.CpuTemp = GetBool(s, "cpu_temp", cfg.CpuTemp);
                cfg.CpuPower = GetBool(s, "cpu_power", cfg.CpuPower);
                cfg.GpuTemp = GetBool(s, "gpu_temp", cfg.GpuTemp);
                cfg.GpuLoad = GetBool(s, "gpu_load", cfg.GpuLoad);
            }

            object cObj;
            if (root.TryGetValue("controls", out cObj) && cObj is Dictionary<string, object>)
            {
                var c = (Dictionary<string, object>)cObj;
                cfg.CtrlSleep = GetBool(c, "sleep", false);
                cfg.CtrlRestart = GetBool(c, "restart", false);
                cfg.CtrlShutdown = GetBool(c, "shutdown", false);
            }

            bool hasPort = false;
            bool hasTls = false;
            object mObj;
            if (root.TryGetValue("mqtt", out mObj) && mObj is Dictionary<string, object>)
            {
                var m = (Dictionary<string, object>)mObj;
                cfg.MqttHost = GetStr(m, "host", "");
                hasPort = m.ContainsKey("port") && m["port"] != null;
                cfg.MqttPort = GetInt(m, "port", 1883);
                cfg.MqttUser = GetStr(m, "username", "");
                cfg.MqttPass = GetStr(m, "password", "");
                hasTls = m.ContainsKey("tls") && m["tls"] != null;
                cfg.MqttTls = GetBool(m, "tls", false);
            }

            // Optional reuse of HASS.Agent appsettings.json
            if (!string.IsNullOrEmpty(cfg.HassAgentAppSettings) && File.Exists(cfg.HassAgentAppSettings))
            {
                var ha = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfg.HassAgentAppSettings, Encoding.UTF8));
                if (string.IsNullOrEmpty(cfg.MqttHost)) cfg.MqttHost = GetStr(ha, "MqttAddress", "");
                if (!hasPort) cfg.MqttPort = GetInt(ha, "MqttPort", cfg.MqttPort);
                if (string.IsNullOrEmpty(cfg.MqttUser)) cfg.MqttUser = GetStr(ha, "MqttUsername", "");
                if (string.IsNullOrEmpty(cfg.MqttPass)) cfg.MqttPass = GetStr(ha, "MqttPassword", "");
                if (!hasTls) cfg.MqttTls = GetBool(ha, "MqttUseTls", cfg.MqttTls);
                string haDev = GetStr(ha, "DeviceName", "");
                if (string.IsNullOrEmpty(cfg.DeviceName) && !string.IsNullOrEmpty(haDev)) cfg.DeviceName = haDev;
                if (cfg.DeviceIdentifiers.Count == 0 && !string.IsNullOrEmpty(haDev))
                {
                    cfg.DeviceIdentifiers.Add("hass.agent-" + haDev);
                }
            }

            if (cfg.MqttPort < 1 || cfg.MqttPort > 65535)
            {
                throw new InvalidDataException("Invalid mqtt.port: " + cfg.MqttPort);
            }

            string hostName = Environment.MachineName;
            string slug = Slugify(hostName);
            if (string.IsNullOrEmpty(cfg.DeviceName)) cfg.DeviceName = hostName;
            if (string.IsNullOrEmpty(cfg.BaseTopic)) cfg.BaseTopic = slug;
            if (string.IsNullOrEmpty(cfg.DeviceId)) cfg.DeviceId = "win_lhm_" + slug;
            if (cfg.DeviceIdentifiers.Count == 0) cfg.DeviceIdentifiers.Add(cfg.DeviceId);

            return cfg;
        }

        private static double? ParseValueNumber(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var m = NumRegex.Match(s);
            double v;
            if (m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
            {
                return v;
            }
            return null;
        }

        private static void WalkLhmNode(object node, string hwKind, string group, LhmMetrics m)
        {
            var dict = node as Dictionary<string, object>;
            if (dict == null) return;

            object tObj, vObj, cObj;
            string text = dict.TryGetValue("Text", out tObj) ? Convert.ToString(tObj) : "";
            string val = dict.TryGetValue("Value", out vObj) ? Convert.ToString(vObj) : "";

            string curHw = hwKind;
            string curGroup = group;

            string textLower = text.ToLowerInvariant();
            if (textLower.Contains("nvidia") ||
                textLower.Contains("radeon") ||
                textLower.Contains("geforce") ||
                textLower.Contains("uhd graphics") ||
                textLower.Contains("hd graphics") ||
                textLower.Contains("iris") ||
                (textLower.Contains("intel") && textLower.Contains("graphics")) ||
                GpuArcRegex.IsMatch(textLower))
            {
                curHw = "gpu";
            }
            else if (textLower.Contains("intel") &&
                (textLower.Contains("core") || textLower.Contains("xeon") || textLower.Contains("pentium") ||
                 textLower.Contains("celeron") || textLower.Contains("atom") || textLower.Contains("processor") ||
                 textLower.Contains("cpu")) &&
                string.IsNullOrEmpty(hwKind))
            {
                curHw = "cpu";
            }
            else if ((textLower.Contains("amd") && textLower.Contains("ryzen")) || textLower.Contains("threadripper"))
            {
                curHw = "cpu";
            }

            if (text == "Temperatures" || text == "Powers" || text == "Load")
            {
                curGroup = text;
            }

            if (curGroup == "Temperatures" && val.IndexOf("C", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (curHw == "gpu")
                {
                    if (text == "GPU Core" && !m.GpuTemp.HasValue) m.GpuTemp = ParseValueNumber(val);
                    else if (text == "GPU Hot Spot" && !m.GpuTemp.HasValue) m.GpuTemp = ParseValueNumber(val);
                }
                else if (curHw == "cpu")
                {
                    if (text == "CPU Package") m.CpuTemp = ParseValueNumber(val);
                    else if ((text.Contains("Tctl") || text.Contains("Tdie")) && !m.CpuTemp.HasValue) m.CpuTemp = ParseValueNumber(val);
                    else if (text == "Core Average" && !m.CpuTemp.HasValue) m.CpuTemp = ParseValueNumber(val);
                    else if (text == "Core Max" && !m.CpuTemp.HasValue) m.CpuTemp = ParseValueNumber(val);
                }
            }
            else if (curGroup == "Powers" && curHw == "cpu" && val.IndexOf("W", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (text == "CPU Package" && !m.CpuPower.HasValue) m.CpuPower = ParseValueNumber(val);
            }
            else if (curGroup == "Load" && curHw == "gpu" && val.IndexOf("%", StringComparison.Ordinal) >= 0)
            {
                if (text == "GPU Core" && !m.GpuLoad.HasValue) m.GpuLoad = ParseValueNumber(val);
            }

            if (dict.TryGetValue("Children", out cObj) && cObj is IEnumerable && !(cObj is string))
            {
                foreach (object child in (IEnumerable)cObj)
                {
                    WalkLhmNode(child, curHw, curGroup, m);
                }
            }
        }

        private static LhmMetrics ReadLhm(Config cfg)
        {
            var m = new LhmMetrics();
            if (!cfg.LhmEnabled) return m;
            if (!cfg.CpuTemp && !cfg.CpuPower && !cfg.GpuTemp && !cfg.GpuLoad) return m;
            try
            {
                var req = (HttpWebRequest)WebRequest.Create(cfg.LhmUrl);
                req.Proxy = null;
                req.Timeout = 5000;
                req.ReadWriteTimeout = 5000;
                using (var resp = req.GetResponse())
                using (var stream = resp.GetResponseStream())
                using (var sr = new StreamReader(stream, Encoding.UTF8))
                {
                    string raw = sr.ReadToEnd();
                    object obj = Json.DeserializeObject(raw);
                    WalkLhmNode(obj, "", "", m);
                }
            }
            catch (Exception ex)
            {
                Log("LHM read error: " + ex.Message);
            }
            return m;
        }

        private static void ReadNicSpeeds(string preferred, out double dlKbs, out double ulKbs, out string nicUsed)
        {
            dlKbs = 0.0;
            ulKbs = 0.0;
            nicUsed = "";
            try
            {
                NetworkInterface chosen = null;
                long bestTraffic = -1;
                long bestRx = 0;
                long bestTx = 0;
                bool haveBestStats = false;
                bool useAuto = string.IsNullOrEmpty(preferred) || string.Equals(preferred, "auto", StringComparison.OrdinalIgnoreCase);

                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    if (!useAuto)
                    {
                        if (ni.Name.IndexOf(preferred, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            chosen = ni;
                            break;
                        }
                        continue;
                    }

                    if (ni.Name.IndexOf("VMnet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        ni.Name.IndexOf("Default Switch", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    try
                    {
                        var st = ni.GetIPStatistics();
                        long rxCur = st.BytesReceived;
                        long txCur = st.BytesSent;
                        long total = rxCur + txCur;
                        if (total > bestTraffic)
                        {
                            bestTraffic = total;
                            bestRx = rxCur;
                            bestTx = txCur;
                            haveBestStats = true;
                            chosen = ni;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("NIC skip " + ni.Name + ": " + ex.Message);
                    }
                }
                if (chosen == null) return;

                nicUsed = chosen.Name;
                long rx = bestRx;
                long tx = bestTx;
                if (!haveBestStats)
                {
                    var stats = chosen.GetIPStatistics();
                    rx = stats.BytesReceived;
                    tx = stats.BytesSent;
                }
                DateTime now = DateTime.UtcNow;

                if (_prevNicId == chosen.Id && _prevNicTs != DateTime.MinValue)
                {
                    double dt = (now - _prevNicTs).TotalSeconds;
                    if (dt > 0.2 && rx >= _prevRx && tx >= _prevTx)
                    {
                        dlKbs = Math.Round((rx - _prevRx) / dt / 1000.0, 1);
                        ulKbs = Math.Round((tx - _prevTx) / dt / 1000.0, 1);
                    }
                }
                _prevNicId = chosen.Id;
                _prevRx = rx;
                _prevTx = tx;
                _prevNicTs = now;
            }
            catch (Exception ex)
            {
                Log("NIC read error: " + ex.Message);
            }
        }

        private static string FormatUptime()
        {
            ulong sec = GetTickCount64() / 1000UL;
            ulong days = sec / 86400UL;
            ulong hrs = (sec % 86400UL) / 3600UL;
            ulong mins = (sec % 3600UL) / 60UL;
            if (days > 0) return days + "d " + hrs + "h";
            if (hrs > 0) return hrs + "h " + mins + "m";
            return mins + "m";
        }

        private static Dictionary<string, object> SampleAll(Config cfg, bool waitForDelta)
        {
            var data = new Dictionary<string, object>();

            if (cfg.CpuLoad && DateTime.UtcNow >= _cpuCounterRetryAfter)
            {
                try
                {
                    if (_cpuCounter == null)
                    {
                        _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total", true);
                        _cpuCounter.NextValue();
                        if (waitForDelta) Thread.Sleep(400);
                    }
                    double cpu = Math.Round(_cpuCounter.NextValue(), 1);
                    if (cpu < 0.0) cpu = 0.0;
                    if (cpu > 100.0) cpu = 100.0;
                    data["cpu_load"] = cpu;
                }
                catch (Exception ex)
                {
                    Log("CPU counter error: " + ex.Message);
                    if (_cpuCounter != null)
                    {
                        try { _cpuCounter.Dispose(); } catch { }
                        _cpuCounter = null;
                    }
                    _cpuCounterRetryAfter = DateTime.UtcNow.AddSeconds(60);
                }
            }

            if (cfg.MemoryUsage)
            {
                var mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem) && mem.ullTotalPhys > 0)
                {
                    double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                    data["memory_usage"] = Math.Round(usedGb * 100.0 / totalGb, 1);
                    data["mem_used_gb"] = Math.Round(usedGb, 2);
                    data["mem_total_gb"] = Math.Round(totalGb, 1);
                }
            }

            if (cfg.DiskUsage)
            {
                try
                {
                    var di = new DriveInfo(cfg.DriveLetter + ":\\");
                    if (di.IsReady && di.TotalSize > 0)
                    {
                        double totalGb = di.TotalSize / (1024.0 * 1024.0 * 1024.0);
                        double freeGb = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                        double usedGb = totalGb - freeGb;
                        data["disk_usage"] = Math.Round(usedGb * 100.0 / totalGb, 1);
                        data["disk_used_gb"] = Math.Round(usedGb, 1);
                        data["disk_free_gb"] = Math.Round(freeGb, 1);
                        data["disk_total_gb"] = Math.Round(totalGb, 1);
                    }
                }
                catch (Exception ex)
                {
                    Log("Disk read error: " + ex.Message);
                }
            }

            if (cfg.Uptime)
            {
                data["uptime"] = FormatUptime();
            }

            if (cfg.Download || cfg.Upload)
            {
                double dl, ul;
                string nicUsed;
                ReadNicSpeeds(cfg.NicName, out dl, out ul, out nicUsed);
                if (waitForDelta)
                {
                    Thread.Sleep(500);
                    ReadNicSpeeds(cfg.NicName, out dl, out ul, out nicUsed);
                }
                data["download_kbs"] = dl;
                data["upload_kbs"] = ul;
                data["nic_name"] = nicUsed;
            }

            LhmMetrics lhm = ReadLhm(cfg);
            if (cfg.CpuTemp && lhm.CpuTemp.HasValue) data["cpu_temp"] = Math.Round(lhm.CpuTemp.Value, 1);
            if (cfg.CpuPower && lhm.CpuPower.HasValue) data["cpu_power"] = Math.Round(lhm.CpuPower.Value, 1);
            if (cfg.GpuTemp && lhm.GpuTemp.HasValue) data["gpu_temp"] = Math.Round(lhm.GpuTemp.Value, 1);
            if (cfg.GpuLoad && lhm.GpuLoad.HasValue) data["gpu_load"] = Math.Round(lhm.GpuLoad.Value, 1);

            return data;
        }

        private static string Tr(Config cfg, string en, string zh)
        {
            return cfg.Language.StartsWith("zh") ? zh : en;
        }

        private static void PublishDiscovery(MqttClientMini mqtt, Config cfg, string availTopic, string stateTopic)
        {
            var dev = new Dictionary<string, object>
            {
                { "identifiers", cfg.DeviceIdentifiers.ToArray() },
                { "name", cfg.DeviceName },
                { "manufacturer", "Microsoft" },
                { "model", "Windows " + Environment.OSVersion.Version.ToString() }
            };

            string p = cfg.DiscoveryPrefix;
            string did = cfg.DeviceId;
            string b = cfg.BaseTopic;

            // Connectivity binary sensor (no availability_topic so off shows cleanly)
            var onlineCfg = new Dictionary<string, object>
            {
                { "unique_id", did + "_online" },
                { "default_entity_id", "binary_sensor." + b + "_online" },
                { "name", Tr(cfg, "Online", "在线状态") },
                { "state_topic", availTopic },
                { "payload_on", "online" },
                { "payload_off", "offline" },
                { "device_class", "connectivity" },
                { "icon", "mdi:microsoft-windows" },
                { "device", dev }
            };
            mqtt.Publish(p + "/binary_sensor/" + did + "/online/config", Json.Serialize(onlineCfg), true);

            Action<string, string, string, string, string, string, string> pubSensor =
                delegate(string slug, string name, string field, string unit, string devCls, string stCls, string icon)
                {
                    var d = new Dictionary<string, object>
                    {
                        { "unique_id", did + "_" + slug },
                        { "default_entity_id", "sensor." + b + "_" + slug },
                        { "name", name },
                        { "state_topic", stateTopic },
                        { "value_template", "{{ value_json.get('" + field + "') }}" },
                        { "availability_topic", availTopic },
                        { "payload_available", "online" },
                        { "payload_not_available", "offline" },
                        { "icon", icon },
                        { "device", dev }
                    };
                    if (!string.IsNullOrEmpty(unit)) d["unit_of_measurement"] = unit;
                    if (!string.IsNullOrEmpty(devCls)) d["device_class"] = devCls;
                    if (!string.IsNullOrEmpty(stCls)) d["state_class"] = stCls;
                    mqtt.Publish(p + "/sensor/" + did + "/" + slug + "/config", Json.Serialize(d), true);
                };

            if (cfg.CpuLoad) pubSensor("cpu_load", Tr(cfg, "CPU Load", "CPU 负载"), "cpu_load", "%", "", "measurement", "mdi:cpu-64-bit");
            if (cfg.MemoryUsage) pubSensor("memory_usage", Tr(cfg, "Memory Usage", "内存占用"), "memory_usage", "%", "", "measurement", "mdi:memory");
            if (cfg.DiskUsage) pubSensor("disk_usage", Tr(cfg, "Disk Usage", "磁盘占用"), "disk_usage", "%", "", "measurement", "mdi:harddisk");
            if (cfg.Uptime) pubSensor("uptime", Tr(cfg, "Uptime", "运行时间"), "uptime", "", "", "", "mdi:clock-outline");
            if (cfg.Download) pubSensor("download", Tr(cfg, "Download Speed", "下载速度"), "download_kbs", "kB/s", "data_rate", "measurement", "mdi:download-network");
            if (cfg.Upload) pubSensor("upload", Tr(cfg, "Upload Speed", "上传速度"), "upload_kbs", "kB/s", "data_rate", "measurement", "mdi:upload-network");
            if (cfg.CpuTemp) pubSensor("cpu_temp", Tr(cfg, "CPU Temp", "CPU 温度"), "cpu_temp", "°C", "temperature", "measurement", "mdi:thermometer");
            if (cfg.CpuPower) pubSensor("cpu_power", Tr(cfg, "CPU Power", "CPU 功耗"), "cpu_power", "W", "power", "measurement", "mdi:flash");
            if (cfg.GpuTemp) pubSensor("gpu_temp", Tr(cfg, "GPU Temp", "GPU 温度"), "gpu_temp", "°C", "temperature", "measurement", "mdi:thermometer-lines");
            if (cfg.GpuLoad) pubSensor("gpu_load", Tr(cfg, "GPU Load", "GPU 负载"), "gpu_load", "%", "", "measurement", "mdi:expansion-card");

            Action<string, string, string> pubButton = delegate(string slug, string name, string icon)
            {
                var d = new Dictionary<string, object>
                {
                    { "unique_id", did + "_" + slug },
                    { "default_entity_id", "button." + b + "_" + slug },
                    { "name", name },
                    { "command_topic", b + "/cmd/" + slug },
                    { "payload_press", "PRESS" },
                    { "availability_topic", availTopic },
                    { "payload_available", "online" },
                    { "payload_not_available", "offline" },
                    { "icon", icon },
                    { "device", dev }
                };
                mqtt.Publish(p + "/button/" + did + "/" + slug + "/config", Json.Serialize(d), true);
            };

            if (cfg.CtrlSleep) pubButton("sleep", Tr(cfg, "Sleep", "立即休眠"), "mdi:power-sleep");
            if (cfg.CtrlRestart) pubButton("restart", Tr(cfg, "Restart", "立即重启"), "mdi:restart");
            if (cfg.CtrlShutdown) pubButton("shutdown", Tr(cfg, "Shut Down", "立即关机"), "mdi:power");

            Log("Published MQTT discovery configs under device_id=" + did + " base_topic=" + b);
        }

        private static bool IsDuplicateCmd(string cmd)
        {
            DateTime now = DateTime.UtcNow;
            DateTime last;
            if (_recentCmds.TryGetValue(cmd, out last) && (now - last).TotalSeconds < 10.0)
            {
                return true;
            }
            _recentCmds[cmd] = now;
            return false;
        }

        private static void HandleCommand(MqttClientMini mqtt, Config cfg, string cmdPrefix, string topic, string payload, bool retain)
        {
            if (string.IsNullOrEmpty(topic) || !topic.StartsWith(cmdPrefix, StringComparison.Ordinal)) return;
            if (retain)
            {
                Log("Ignored retained cmd=" + topic);
                return;
            }
            if (!string.Equals((payload ?? "").Trim(), "PRESS", StringComparison.Ordinal)) return;

            string cmd = topic.Substring(cmdPrefix.Length).Trim().ToLowerInvariant();
            bool enabled = (cmd == "sleep" && cfg.CtrlSleep) ||
                           (cmd == "restart" && cfg.CtrlRestart) ||
                           (cmd == "shutdown" && cfg.CtrlShutdown);
            if (!enabled) return;

            if (IsDuplicateCmd(cmd))
            {
                Log("Dedup skipped cmd=" + cmd);
                return;
            }

            if (cmd == "sleep")
            {
                Log("Remote sleep requested -> publishing offline & suspending");
                mqtt.Dispose();
                if (!SetSuspendState(false, false, false))
                {
                    Log("SetSuspendState failed err=" + Marshal.GetLastWin32Error());
                }
            }
            else if (cmd == "restart")
            {
                Log("Remote restart requested -> publishing offline & rebooting");
                mqtt.Dispose();
                Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false });
                Environment.Exit(0);
            }
            else if (cmd == "shutdown")
            {
                Log("Remote shutdown requested -> publishing offline & shutting down");
                mqtt.Dispose();
                Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false });
                Environment.Exit(0);
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(exeDir, "config.json");
            if (!File.Exists(configPath))
            {
                string alt = @"C:\ProgramData\win-lhm-ha-mqtt\config.json";
                if (File.Exists(alt)) configPath = alt;
            }
            bool once = false;
            string outFile = "";

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--config" && i + 1 < args.Length) configPath = args[++i];
                else if (args[i] == "--once") once = true;
                else if (args[i] == "--out" && i + 1 < args.Length) outFile = args[++i];
            }

            _logPath = Path.Combine(exeDir, "win-lhm-ha-mqtt.log");
            Config cfg;
            try
            {
                cfg = LoadConfig(configPath);
            }
            catch (Exception ex)
            {
                Log("Config error: " + ex.Message);
                if (once) Console.Error.WriteLine("Config error: " + ex.Message);
                return 1;
            }

            if (once)
            {
                var sample = SampleAll(cfg, true);
                string json = Json.Serialize(sample);
                if (!string.IsNullOrEmpty(outFile))
                {
                    File.WriteAllText(outFile, json, new UTF8Encoding(false));
                }
                else
                {
                    Console.WriteLine(json);
                }
                return 0;
            }

            if (string.IsNullOrEmpty(cfg.MqttHost))
            {
                Log("MQTT host is empty in " + configPath + "; exiting.");
                return 1;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, @"Global\WinLhmHaMqtt_" + Slugify(cfg.DeviceId), out createdNew))
            {
                if (!createdNew) return 0;

                string availTopic = cfg.BaseTopic + "/availability";
                string stateTopic = cfg.BaseTopic + "/state";
                Log("Started device=" + cfg.DeviceId + " interval=" + cfg.IntervalSeconds + "s");

                // Prime counters
                SampleAll(cfg, false);

                bool anyCtrl = cfg.CtrlSleep || cfg.CtrlRestart || cfg.CtrlShutdown;
                string cmdPrefix = cfg.BaseTopic + "/cmd/";

                using (var mqtt = new MqttClientMini(
                    cfg.MqttHost, cfg.MqttPort, cfg.MqttUser, cfg.MqttPass, cfg.MqttTls,
                    "win-lhm-ha-" + Slugify(cfg.DeviceId), availTopic))
                {
                    mqtt.OnLog = Log;
                    bool discovered = false;
                    while (true)
                    {
                        try
                        {
                            if (!mqtt.IsConnected)
                            {
                                mqtt.Connect();
                                mqtt.Publish(availTopic, "online", true);
                                Log("MQTT connected to " + cfg.MqttHost + ":" + cfg.MqttPort + " tls=" + cfg.MqttTls);
                                if (anyCtrl)
                                {
                                    mqtt.Subscribe(cmdPrefix + "#");
                                    Log("Subscribed to " + cmdPrefix + "#");
                                }
                                if (!discovered)
                                {
                                    PublishDiscovery(mqtt, cfg, availTopic, stateTopic);
                                    discovered = true;
                                }
                            }

                            var sample = SampleAll(cfg, false);
                            mqtt.Publish(stateTopic, Json.Serialize(sample), true);

                            DateTime nextTick = DateTime.UtcNow.AddSeconds(cfg.IntervalSeconds);
                            while (DateTime.UtcNow < nextTick)
                            {
                                mqtt.PingIfNeeded();
                                int waitMs = (int)Math.Min(500, Math.Max(50, (nextTick - DateTime.UtcNow).TotalMilliseconds));
                                if (anyCtrl)
                                {
                                    mqtt.PollIncoming(waitMs, delegate(string t, string p, bool r) { HandleCommand(mqtt, cfg, cmdPrefix, t, p, r); });
                                    if (!mqtt.IsConnected) break;
                                }
                                else
                                {
                                    Thread.Sleep(waitMs);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Log("Loop error: " + ex.Message);
                            try { mqtt.Dispose(); } catch { }
                            discovered = false;
                            Thread.Sleep(5000);
                        }
                    }
                }
            }
        }
    }
}
