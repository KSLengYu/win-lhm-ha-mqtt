using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WinHaBridge
{
    internal sealed class BrokerConfig
    {
        public bool Enabled;
        public string Host;
        public int Port;
        public string Username;
        public string Password;
        public bool UseTls;

        public BrokerConfig() { Enabled = false; Host = ""; Port = 1883; Username = ""; Password = ""; UseTls = false; }

        public BrokerConfig Clone()
        {
            BrokerConfig c = new BrokerConfig();
            c.Enabled = Enabled; c.Host = Host; c.Port = Port;
            c.Username = Username; c.Password = Password; c.UseTls = UseTls;
            return c;
        }
    }

    internal sealed class SensorDef
    {
        public bool Enabled;
        public string Id;
        public string UniqueId;
        public string EntityId;
        public string Name;
        public string Source; // "lhm" or "wmi"
        public string MatchHw;
        public string MatchGroup;
        public string MatchName;
        public string FallbackName;
        public string SensorId;
        public string Unit;
        public string DeviceClass;
        public string StateClass;
        public string Icon;
        public int Decimals;

        public SensorDef()
        {
            Enabled = true; Id = ""; UniqueId = ""; EntityId = ""; Name = "";
            Source = "lhm"; MatchHw = ""; MatchGroup = ""; MatchName = "";
            FallbackName = ""; SensorId = ""; Unit = ""; DeviceClass = "";
            StateClass = "measurement"; Icon = "mdi:gauge"; Decimals = 1;
        }

        public SensorDef Clone()
        {
            SensorDef s = new SensorDef();
            s.Enabled = Enabled; s.Id = Id; s.UniqueId = UniqueId; s.EntityId = EntityId;
            s.Name = Name; s.Source = Source; s.MatchHw = MatchHw; s.MatchGroup = MatchGroup;
            s.MatchName = MatchName; s.FallbackName = FallbackName; s.SensorId = SensorId;
            s.Unit = Unit; s.DeviceClass = DeviceClass; s.StateClass = StateClass;
            s.Icon = Icon; s.Decimals = Decimals;
            return s;
        }

        public string DescribeMatch()
        {
            if (Source == "wmi") return "Lenovo WMI: " + MatchName;
            if (!string.IsNullOrEmpty(SensorId) && SensorId.Length < 48) return SensorId;
            return MatchHw + " / " + MatchGroup + " / " + MatchName;
        }
    }

    internal sealed class AppConfig
    {
        public string DeviceName;
        public string DeviceSlug;
        public List<string> DeviceIdentifiers;
        public string DiscoveryPrefix;
        public string BaseTopic;
        public string ClientId;
        public int IntervalSeconds;
        public string LhmUrl;
        public string HassAppSettingsPath;
        public bool EnableHardwareSensors;
        public bool EnableLenovoWmi;
        public bool EnableEcModeControl;
        public bool EnableSystemSensors;
        public bool EnableNetworkThroughput;
        public bool EnableMediaSync;
        public bool EnableRemoteButtons;
        public string NetworkAdapterGuid;
        public List<string> DiskDrives;
        public Dictionary<string, Dictionary<string, string>> SystemOverrides;
        public BrokerConfig LanMqtt;
        public BrokerConfig CloudMqtt;
        public List<SensorDef> Sensors;
        public List<CommandDef> Commands;

        public AppConfig()
        {
            string host = Environment.MachineName;
            string slug = MakeSlug(host);
            bool hasLenovo = HardwareReader.IsLenovoLegionWmiSupported();
            DeviceName = host;
            DeviceSlug = slug;
            DeviceIdentifiers = new List<string>();
            DeviceIdentifiers.Add("winhabridge-" + slug);
            DiscoveryPrefix = "homeassistant";
            BaseTopic = "winhabridge/" + slug;
            ClientId = "winhabridge-" + slug;
            IntervalSeconds = 5;
            LhmUrl = "http://127.0.0.1:8085/data.json";
            HassAppSettingsPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"HASS.Agent\Client\config\appsettings.json");
            EnableHardwareSensors = true;
            EnableLenovoWmi = hasLenovo;
            EnableEcModeControl = hasLenovo;
            EnableSystemSensors = true;
            EnableNetworkThroughput = true;
            EnableMediaSync = true;
            EnableRemoteButtons = true;
            NetworkAdapterGuid = "auto";
            DiskDrives = new List<string>();
            DiskDrives.Add("C");
            SystemOverrides = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            LanMqtt = new BrokerConfig();
            LanMqtt.Enabled = true; LanMqtt.Port = 1883; LanMqtt.UseTls = false;
            CloudMqtt = new BrokerConfig();
            CloudMqtt.Enabled = false; CloudMqtt.Port = 8883; CloudMqtt.UseTls = true;
            Sensors = new List<SensorDef>();
            Commands = new List<CommandDef>();
        }

        public static string MakeSlug(string raw)
        {
            string s = Regex.Replace((raw ?? "win").ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
            return string.IsNullOrEmpty(s) ? "win" : s;
        }

        public AppConfig Clone()
        {
            AppConfig c = new AppConfig();
            c.DeviceName = DeviceName; c.DeviceSlug = DeviceSlug;
            c.DeviceIdentifiers = new List<string>(DeviceIdentifiers);
            c.DiscoveryPrefix = DiscoveryPrefix; c.BaseTopic = BaseTopic;
            c.ClientId = ClientId; c.IntervalSeconds = IntervalSeconds;
            c.LhmUrl = LhmUrl; c.HassAppSettingsPath = HassAppSettingsPath;
            c.EnableHardwareSensors = EnableHardwareSensors;
            c.EnableLenovoWmi = EnableLenovoWmi; c.EnableEcModeControl = EnableEcModeControl;
            c.EnableSystemSensors = EnableSystemSensors; c.EnableNetworkThroughput = EnableNetworkThroughput;
            c.EnableMediaSync = EnableMediaSync; c.EnableRemoteButtons = EnableRemoteButtons;
            c.NetworkAdapterGuid = NetworkAdapterGuid;
            c.DiskDrives = new List<string>(DiskDrives);
            c.SystemOverrides = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Dictionary<string, string>> kv in SystemOverrides)
            {
                c.SystemOverrides[kv.Key] = new Dictionary<string, string>(kv.Value, StringComparer.OrdinalIgnoreCase);
            }
            c.LanMqtt = LanMqtt.Clone();
            c.CloudMqtt = CloudMqtt.Clone();
            c.Sensors = new List<SensorDef>();
            for (int i = 0; i < Sensors.Count; i++) c.Sensors.Add(Sensors[i].Clone());
            c.Commands = new List<CommandDef>();
            for (int i = 0; i < Commands.Count; i++) c.Commands.Add(Commands[i].Clone());
            return c;
        }
    }

    internal static class JsonHelper
    {
        public static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        public static string Pretty(string json)
        {
            if (string.IsNullOrEmpty(json)) return "";
            StringBuilder sb = new StringBuilder(json.Length * 2);
            bool inQuotes = false, escaped = false;
            int indent = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escaped) { sb.Append(ch); escaped = false; continue; }
                if (ch == '\\' && inQuotes) { sb.Append(ch); escaped = true; continue; }
                if (ch == '"') { sb.Append(ch); inQuotes = !inQuotes; continue; }
                if (inQuotes) { sb.Append(ch); continue; }
                if (ch == '{' || ch == '[') { sb.Append(ch); sb.Append(Environment.NewLine); indent++; AppendIndent(sb, indent); }
                else if (ch == '}' || ch == ']') { sb.Append(Environment.NewLine); if (indent > 0) indent--; AppendIndent(sb, indent); sb.Append(ch); }
                else if (ch == ',') { sb.Append(ch); sb.Append(Environment.NewLine); AppendIndent(sb, indent); }
                else if (ch == ':') sb.Append(": ");
                else if (!char.IsWhiteSpace(ch)) sb.Append(ch);
            }
            return sb.ToString();
        }

        private static void AppendIndent(StringBuilder sb, int level)
        {
            for (int i = 0; i < level; i++) sb.Append("  ");
        }
    }

    internal sealed class MqttClientMini : IDisposable
    {
        private const int MaxPacketBytes = 1024 * 1024;
        private readonly BrokerConfig _broker;
        private readonly string _clientId;
        private readonly string _availTopic;
        private TcpClient _tcp;
        private Stream _stream;
        private bool _healthy;
        private DateTime _lastPing = DateTime.UtcNow;
        private ushort _nextPacketId = 1;

        public bool IsConnected { get { return _healthy && _tcp != null && _tcp.Connected && _stream != null; } }

        public MqttClientMini(BrokerConfig broker, string clientId, string availTopic)
        {
            _broker = broker; _clientId = clientId; _availTopic = availTopic;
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
            using (MemoryStream ms = new MemoryStream())
            {
                ms.WriteByte(header);
                WriteVarLength(ms, body.Length);
                if (body.Length > 0) ms.Write(body, 0, body.Length);
                byte[] pkt = ms.ToArray();
                try { _stream.Write(pkt, 0, pkt.Length); _stream.Flush(); }
                catch { _healthy = false; throw; }
            }
        }

        public void Connect(int connectTimeoutMs)
        {
            Dispose();
            _tcp = new TcpClient();
            IAsyncResult ar = _tcp.BeginConnect(_broker.Host, _broker.Port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(connectTimeoutMs, false))
            {
                try { _tcp.Close(); } catch { }
                _tcp = null;
                throw new TimeoutException("TCP connect timeout " + _broker.Host + ":" + _broker.Port);
            }
            _tcp.EndConnect(ar);
            _tcp.SendTimeout = 5000;
            _tcp.ReceiveTimeout = 5000;
            Stream raw = _tcp.GetStream();
            if (_broker.UseTls)
            {
                SslStream ssl = new SslStream(raw, false);
                ssl.AuthenticateAsClient(_broker.Host);
                _stream = ssl;
            }
            else _stream = raw;

            using (MemoryStream body = new MemoryStream())
            {
                byte[] proto = EncodeUtf8String("MQTT");
                body.Write(proto, 0, proto.Length);
                body.WriteByte(4);
                byte flags = 0x02;
                bool hasWill = !string.IsNullOrEmpty(_availTopic);
                bool hasUser = !string.IsNullOrEmpty(_broker.Username);
                bool hasPass = hasUser && !string.IsNullOrEmpty(_broker.Password);
                if (hasWill) flags |= 0x04 | 0x20;
                if (hasUser) flags |= 0x80;
                if (hasPass) flags |= 0x40;
                body.WriteByte(flags);
                body.WriteByte(0); body.WriteByte(60);
                byte[] cid = EncodeUtf8String(_clientId);
                body.Write(cid, 0, cid.Length);
                if (hasWill)
                {
                    byte[] wt = EncodeUtf8String(_availTopic); byte[] wp = EncodeUtf8String("offline");
                    body.Write(wt, 0, wt.Length); body.Write(wp, 0, wp.Length);
                }
                if (hasUser) { byte[] ub = EncodeUtf8String(_broker.Username); body.Write(ub, 0, ub.Length); }
                if (hasPass) { byte[] pb = EncodeUtf8String(_broker.Password); body.Write(pb, 0, pb.Length); }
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
                throw new IOException("MQTT CONNECT rejected rc=" + ack[3]);
            }
            _healthy = true;
            _lastPing = DateTime.UtcNow;
        }

        public void Publish(string topic, string payload, bool retain)
        {
            PublishBytes(topic, Encoding.UTF8.GetBytes(payload ?? ""), retain);
        }

        public void PublishBytes(string topic, byte[] payload, bool retain)
        {
            byte header = (byte)(0x30 | (retain ? 0x01 : 0x00));
            using (MemoryStream body = new MemoryStream())
            {
                byte[] tb = EncodeUtf8String(topic);
                body.Write(tb, 0, tb.Length);
                if (payload != null && payload.Length > 0) body.Write(payload, 0, payload.Length);
                SendPacket(header, body.ToArray());
            }
            _lastPing = DateTime.UtcNow;
        }

        public void Subscribe(string topicFilter)
        {
            ushort pid = _nextPacketId++;
            if (_nextPacketId == 0) _nextPacketId = 1;
            using (MemoryStream body = new MemoryStream())
            {
                body.WriteByte((byte)((pid >> 8) & 0xFF));
                body.WriteByte((byte)(pid & 0xFF));
                byte[] tb = EncodeUtf8String(topicFilter);
                body.Write(tb, 0, tb.Length);
                body.WriteByte(0x00);
                SendPacket(0x82, body.ToArray());
            }
            int prevReadTo = _stream.ReadTimeout;
            try
            {
                _stream.ReadTimeout = 5000;
                for (int tries = 0; tries < 16; tries++)
                {
                    int hdr = _stream.ReadByte();
                    if (hdr < 0) { _healthy = false; throw new IOException("MQTT SUBACK EOF"); }
                    int rem = ReadRemainingLength();
                    if (rem > MaxPacketBytes) { _healthy = false; throw new IOException("MQTT packet too large"); }
                    byte[] resp = rem > 0 ? ReadExact(rem) : new byte[0];
                    if ((hdr & 0xF0) == 0x90)
                    {
                        if (resp.Length < 3 || resp[2] == 0x80) { _healthy = false; throw new IOException("MQTT SUBSCRIBE rejected"); }
                        _lastPing = DateTime.UtcNow;
                        return;
                    }
                }
                _healthy = false;
                throw new IOException("MQTT SUBACK timeout");
            }
            finally { try { if (_stream != null) _stream.ReadTimeout = prevReadTo; } catch { } }
        }

        private byte[] ReadExact(int n)
        {
            byte[] buf = new byte[n]; int got = 0;
            while (got < n)
            {
                int r = _stream.Read(buf, got, n - got);
                if (r <= 0) { _healthy = false; throw new IOException("MQTT EOF"); }
                got += r;
            }
            return buf;
        }

        private int ReadRemainingLength()
        {
            int mult = 1, val = 0;
            for (int i = 0; i < 4; i++)
            {
                int b = _stream.ReadByte();
                if (b < 0) { _healthy = false; throw new IOException("MQTT EOF"); }
                val += (b & 127) * mult;
                if ((b & 128) == 0) return val;
                mult *= 128;
            }
            _healthy = false;
            throw new IOException("MQTT bad length");
        }

        public void PollIncoming(int timeoutMs, Action<string, string, bool> onMessage)
        {
            if (!IsConnected) throw new IOException("MQTT disconnected");
            if (timeoutMs < 1) timeoutMs = 1;
            int header = -1;
            if (!_broker.UseTls)
            {
                if (!_tcp.Client.Poll(timeoutMs * 1000, SelectMode.SelectRead)) return;
                header = _stream.ReadByte();
                if (header < 0) { _healthy = false; throw new IOException("MQTT EOF"); }
            }
            else
            {
                int prevTo = _stream.ReadTimeout;
                try
                {
                    _stream.ReadTimeout = timeoutMs;
                    header = _stream.ReadByte();
                    if (header < 0) { _healthy = false; throw new IOException("MQTT EOF"); }
                }
                catch (IOException ex)
                {
                    SocketException se = ex.InnerException as SocketException;
                    if (se != null && se.SocketErrorCode == SocketError.TimedOut) return;
                    _healthy = false; throw;
                }
                finally { try { if (_stream != null) _stream.ReadTimeout = prevTo; } catch { } }
            }

            string pubTopic = null, pubPayload = null; bool pubRetain = false, hasPub = false;
            int prevReadTo = _stream.ReadTimeout;
            try
            {
                _stream.ReadTimeout = 5000;
                int rem = ReadRemainingLength();
                if (rem > MaxPacketBytes) { _healthy = false; throw new IOException("MQTT packet too large"); }
                byte[] body = rem > 0 ? ReadExact(rem) : new byte[0];
                if ((header & 0xF0) == 0x30 && body.Length >= 2)
                {
                    int qos = (header >> 1) & 0x03;
                    bool retain = (header & 0x01) != 0;
                    int tlen = (body[0] << 8) | body[1];
                    if (2 + tlen <= body.Length)
                    {
                        string topic = Encoding.UTF8.GetString(body, 2, tlen);
                        int pos = 2 + tlen;
                        if (qos > 0)
                        {
                            if (pos + 2 > body.Length) return;
                            byte hi = body[pos], lo = body[pos + 1]; pos += 2;
                            if (qos == 1) SendPacket(0x40, new byte[] { hi, lo });
                            else return;
                        }
                        pubTopic = topic;
                        pubPayload = pos < body.Length ? Encoding.UTF8.GetString(body, pos, body.Length - pos) : "";
                        pubRetain = retain; hasPub = true;
                    }
                }
            }
            finally { try { if (_stream != null) _stream.ReadTimeout = prevReadTo; } catch { } }
            if (hasPub && onMessage != null) onMessage(pubTopic, pubPayload, pubRetain);
        }

        public void PingIfNeeded()
        {
            if (!IsConnected) throw new IOException("MQTT disconnected");
            if ((DateTime.UtcNow - _lastPing).TotalSeconds >= 35)
            {
                SendPacket(0xC0, new byte[0]);
                _lastPing = DateTime.UtcNow;
            }
        }

        public void DisconnectClean()
        {
            try
            {
                if (_healthy && _stream != null && _tcp != null && _tcp.Connected)
                {
                    if (!string.IsNullOrEmpty(_availTopic)) { try { Publish(_availTopic, "offline", true); } catch { } }
                    try { SendPacket(0xE0, new byte[0]); } catch { }
                }
            }
            catch { }
            Dispose();
        }

        public void Dispose()
        {
            _healthy = false;
            try { if (_stream != null) _stream.Dispose(); } catch { }
            try { if (_tcp != null) _tcp.Close(); } catch { }
            _stream = null; _tcp = null;
        }
    }

    internal sealed class AgentEngine
    {
        public readonly string BaseDir;
        public readonly string ConfigPath;
        public readonly string LogPath;
        private readonly object _lock = new object();
        private AppConfig _cfg;
        private Thread _worker;
        private volatile bool _stopRequested;
        private volatile bool _forceSync;
        private volatile bool _forceReconnect;
        private volatile bool _forceDiscover;
        private volatile bool _forceMediaNow;

        public string ActiveLink = "未连接";
        public string LastPublishText = "-";
        public int ErrorCount = 0;
        public int ActiveSensorCount = 0;
        public string LastEcMode = "";
        public string LastMediaSummary = "空闲";
        public int LastVolume = 0;
        public bool LastMuted = false;
        public double LastDownKBps = 0.0;
        public double LastUpKBps = 0.0;
        public string LastNicName = "";
        public Dictionary<string, string> LiveValues = new Dictionary<string, string>();
        public event Action StatusChanged;
        public event Action<string> LogAdded;

        public AgentEngine(string baseDir)
        {
            BaseDir = baseDir;
            ConfigPath = Path.Combine(baseDir, "config.json");
            LogPath = Path.Combine(baseDir, "agent.log");
            Directory.CreateDirectory(baseDir);
            _cfg = LoadOrCreateConfig();
        }

        public AppConfig GetConfigSnapshot() { lock (_lock) { return _cfg.Clone(); } }

        public void SaveConfigAndReconnect(AppConfig newCfg)
        {
            lock (_lock) { _cfg = newCfg.Clone(); WriteConfigFile(_cfg); }
            Log("配置已保存，正在重连 MQTT 并重新发布 HA 实体发现...");
            _forceReconnect = true; _forceDiscover = true; _forceSync = true; _forceMediaNow = true;
        }

        public void TriggerSyncNow() { _forceDiscover = true; _forceSync = true; _forceMediaNow = true; }

        public void Start()
        {
            if (_worker != null && _worker.IsAlive) return;
            _stopRequested = false;
            _worker = new Thread(WorkerLoop);
            _worker.IsBackground = true;
            _worker.Name = "WinHaBridgeWorker";
            _worker.Start();
        }

        public void Stop()
        {
            _stopRequested = true;
            if (_worker != null && _worker.IsAlive) _worker.Join(3000);
        }

        public void Log(string msg)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + msg;
            try
            {
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 1048576L)
                {
                    string bak = LogPath + ".1";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(LogPath, bak);
                }
                File.AppendAllText(LogPath, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
            Action<string> h = LogAdded;
            if (h != null) h(line);
        }

        private void RaiseStatus() { Action h = StatusChanged; if (h != null) h(); }

        public static string TestBroker(BrokerConfig b, string prefix)
        {
            if (b == null || string.IsNullOrEmpty(b.Host)) return "主机地址为空";
            using (MqttClientMini cli = new MqttClientMini(b, prefix + "-" + Environment.TickCount, ""))
            {
                cli.Connect(3000);
                cli.DisconnectClean();
                return "连接成功";
            }
        }

        public static bool ImportFromHassAgentConfig(AppConfig cfg, out string summary)
        {
            summary = "";
            string appPath = cfg.HassAppSettingsPath;
            if (string.IsNullOrEmpty(appPath) || !File.Exists(appPath))
            {
                summary = "未找到 HASS.Agent 配置文件: " + appPath;
                return false;
            }
            try
            {
                string cfgDir = Path.GetDirectoryName(appPath) ?? "";
                Dictionary<string, object> d = JsonHelper.Serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(appPath, Encoding.UTF8));
                if (d != null)
                {
                    string host = DictStr(d, "MqttAddress");
                    if (!string.IsNullOrEmpty(host))
                    {
                        bool tls = DictBool(d, "MqttUseTls", false);
                        int port = DictInt(d, "MqttPort", tls ? 8883 : 1883);
                        BrokerConfig target = tls ? cfg.CloudMqtt : cfg.LanMqtt;
                        target.Enabled = true; target.Host = host; target.Port = port;
                        target.Username = DictStr(d, "MqttUsername"); target.Password = DictStr(d, "MqttPassword");
                        target.UseTls = tls;
                    }
                    string dev = DictStr(d, "DeviceName");
                    if (!string.IsNullOrEmpty(dev))
                    {
                        cfg.DeviceName = dev;
                        cfg.DeviceSlug = AppConfig.MakeSlug(dev);
                        cfg.DeviceIdentifiers.Clear();
                        cfg.DeviceIdentifiers.Add("hass.agent-" + dev);
                    }
                    string pfx = DictStr(d, "MqttDiscoveryPrefix");
                    if (!string.IsNullOrEmpty(pfx)) cfg.DiscoveryPrefix = pfx.Trim('/');
                }

                // Import sensors.json unique_ids into SystemOverrides
                string sensPath = Path.Combine(cfgDir, "sensors.json");
                int sensImported = 0;
                if (File.Exists(sensPath))
                {
                    object sParsed = JsonHelper.Serializer.DeserializeObject(File.ReadAllText(sensPath, Encoding.UTF8));
                    object[] arr = sParsed as object[];
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length; i++)
                        {
                            Dictionary<string, object> sd = arr[i] as Dictionary<string, object>;
                            if (sd == null) continue;
                            string type = DictStr(sd, "Type");
                            string uid = DictStr(sd, "Id");
                            string ename = DictStr(sd, "EntityName");
                            string q = DictStr(sd, "Query");
                            if (string.IsNullOrEmpty(uid)) continue;
                            string slug = cfg.DeviceSlug;
                            if (type == "CpuLoadSensor") { SetOverride(cfg, "cpuload", uid, "sensor." + slug + "_cpuload", ename); sensImported++; }
                            else if (type == "MemoryUsageSensor") { SetOverride(cfg, "memoryusage", uid, "sensor." + slug + "_memoryusage", ename); sensImported++; }
                            else if (type == "ActiveWindowSensor") { SetOverride(cfg, "activewindow", uid, "sensor." + slug + "_activewindow", ename); sensImported++; }
                            else if (type == "LastBootSensor") { SetOverride(cfg, "lastboot", uid, "sensor." + slug + "_lastboot", ename); sensImported++; }
                            else if (type == "CurrentClockSpeedSensor") { SetOverride(cfg, "clock", uid, "sensor." + slug + "_currentclockspeed", ename); sensImported++; }
                            else if (type == "BatterySensors") { SetOverride(cfg, "battery_pct", uid + "_charge_remaining_percentage", "sensor." + slug + "_battery_charge_remaining_percentage", "Charge Remaining Percentage"); sensImported++; }
                            else if (type == "NetworkSensors" && !string.IsNullOrEmpty(q))
                            {
                                cfg.NetworkAdapterGuid = q;
                                string gClean = Regex.Replace(q.ToLowerInvariant(), @"[^a-z0-9]", "");
                                SetOverride(cfg, "net_status", uid + "_" + gClean, "sensor." + slug + "_network_" + gClean, "Network");
                                sensImported++;
                            }
                            else if (type == "AudioSensors") { SetOverride(cfg, "volume", uid + "_default_device_volume", "sensor." + slug + "_audio_default_device_volume", "Default Device Volume"); sensImported++; }
                            else if (type == "StorageSensors") { SetOverride(cfg, "storage_C", uid + "_c", "sensor." + slug + "_storage_c", "C"); sensImported++; }
                        }
                    }
                }

                // Import commands.json
                string cmdsPath = Path.Combine(cfgDir, "commands.json");
                List<CommandDef> importedCmds = CommandDefaults.ImportFromHassAgent(cmdsPath, cfg.DeviceSlug);
                if (importedCmds.Count > 0) cfg.Commands = importedCmds;

                summary = "已从 HASS.Agent 导入：设备 " + cfg.DeviceName + "，系统映射 " + sensImported + " 项，远程按钮 " + importedCmds.Count + " 个。";
                return true;
            }
            catch (Exception ex)
            {
                summary = "导入失败: " + ex.Message;
                return false;
            }
        }

        private static void SetOverride(AppConfig cfg, string key, string uid, string entityId, string name)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            d["unique_id"] = uid;
            d["entity_id"] = entityId;
            d["name"] = string.IsNullOrEmpty(name) ? key : name;
            cfg.SystemOverrides[key] = d;
        }

        private AppConfig LoadOrCreateConfig()
        {
            if (File.Exists(ConfigPath))
            {
                try { return DeserializeConfig(File.ReadAllText(ConfigPath, Encoding.UTF8)); }
                catch (Exception ex) { Log("读取 config.json 失败，使用默认配置: " + ex.Message); }
            }

            AppConfig cfg = new AppConfig();
            string dummy;
            ImportFromHassAgentConfig(cfg, out dummy);
            string lhmErr;
            List<LhmEntry> entries = HardwareReader.ReadLhmAll(cfg.LhmUrl, out lhmErr);
            cfg.Sensors = SensorAutoDetector.BuildAutoDetected(entries, cfg.DeviceSlug, HardwareReader.IsLenovoLegionWmiSupported());
            if (cfg.Commands.Count == 0) cfg.Commands = CommandDefaults.BuildUniversalDefaults(cfg.DeviceSlug);
            WriteConfigFile(cfg);
            return cfg;
        }

        private void WriteConfigFile(AppConfig cfg)
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["device_name"] = cfg.DeviceName;
            root["device_slug"] = cfg.DeviceSlug;
            root["device_identifiers"] = cfg.DeviceIdentifiers.ToArray();
            root["discovery_prefix"] = cfg.DiscoveryPrefix;
            root["base_topic"] = cfg.BaseTopic;
            root["client_id"] = cfg.ClientId;
            root["interval_seconds"] = cfg.IntervalSeconds;
            root["lhm_url"] = cfg.LhmUrl;
            root["hass_agent_appsettings"] = cfg.HassAppSettingsPath;
            root["enable_hardware_sensors"] = cfg.EnableHardwareSensors;
            root["enable_lenovo_wmi"] = cfg.EnableLenovoWmi;
            root["enable_ec_mode_control"] = cfg.EnableEcModeControl;
            root["enable_system_sensors"] = cfg.EnableSystemSensors;
            root["enable_network_throughput"] = cfg.EnableNetworkThroughput;
            root["enable_media_sync"] = cfg.EnableMediaSync;
            root["enable_remote_buttons"] = cfg.EnableRemoteButtons;
            root["network_adapter_guid"] = cfg.NetworkAdapterGuid;
            root["disk_drives"] = cfg.DiskDrives.ToArray();
            root["system_overrides"] = cfg.SystemOverrides;
            root["lan_mqtt"] = SerializeBroker(cfg.LanMqtt);
            root["cloud_mqtt"] = SerializeBroker(cfg.CloudMqtt);

            List<Dictionary<string, object>> sensList = new List<Dictionary<string, object>>();
            for (int i = 0; i < cfg.Sensors.Count; i++)
            {
                SensorDef s = cfg.Sensors[i];
                Dictionary<string, object> sd = new Dictionary<string, object>();
                sd["enabled"] = s.Enabled; sd["id"] = s.Id; sd["unique_id"] = s.UniqueId;
                sd["entity_id"] = s.EntityId; sd["name"] = s.Name; sd["source"] = s.Source;
                sd["match_hw"] = s.MatchHw; sd["match_group"] = s.MatchGroup;
                sd["match_name"] = s.MatchName; sd["fallback_name"] = s.FallbackName;
                sd["sensor_id"] = s.SensorId; sd["unit"] = s.Unit; sd["device_class"] = s.DeviceClass;
                sd["state_class"] = s.StateClass; sd["icon"] = s.Icon; sd["decimals"] = s.Decimals;
                sensList.Add(sd);
            }
            root["sensors"] = sensList;

            List<Dictionary<string, object>> cmdList = new List<Dictionary<string, object>>();
            for (int i = 0; i < cfg.Commands.Count; i++)
            {
                CommandDef c = cfg.Commands[i];
                Dictionary<string, object> cd = new Dictionary<string, object>();
                cd["enabled"] = c.Enabled; cd["id"] = c.Id; cd["unique_id"] = c.UniqueId;
                cd["entity_id"] = c.EntityId; cd["name"] = c.Name; cd["action_type"] = c.ActionType;
                cd["param"] = c.Param; cd["icon"] = c.Icon;
                cmdList.Add(cd);
            }
            root["commands"] = cmdList;

            string pretty = JsonHelper.Pretty(JsonHelper.Serializer.Serialize(root));
            string tmp = ConfigPath + ".tmp";
            File.WriteAllText(tmp, pretty, new UTF8Encoding(false));
            if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
            File.Move(tmp, ConfigPath);
        }

        private static Dictionary<string, object> SerializeBroker(BrokerConfig b)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["enabled"] = b.Enabled; d["host"] = b.Host; d["port"] = b.Port;
            d["username"] = b.Username; d["password"] = b.Password; d["tls"] = b.UseTls;
            return d;
        }

        private static AppConfig DeserializeConfig(string raw)
        {
            AppConfig cfg = new AppConfig();
            Dictionary<string, object> root = JsonHelper.Serializer.Deserialize<Dictionary<string, object>>(raw);
            if (root == null) return cfg;

            cfg.DeviceName = DictStr(root, "device_name", cfg.DeviceName);
            cfg.DeviceSlug = DictStr(root, "device_slug", AppConfig.MakeSlug(cfg.DeviceName));
            cfg.DiscoveryPrefix = DictStr(root, "discovery_prefix", "homeassistant").Trim('/');
            cfg.BaseTopic = DictStr(root, "base_topic", "winhabridge/" + cfg.DeviceSlug).Trim('/');
            cfg.ClientId = DictStr(root, "client_id", "winhabridge-" + cfg.DeviceSlug);
            cfg.IntervalSeconds = Math.Max(2, DictInt(root, "interval_seconds", 5));
            cfg.LhmUrl = DictStr(root, "lhm_url", "http://127.0.0.1:8085/data.json");
            cfg.HassAppSettingsPath = DictStr(root, "hass_agent_appsettings", cfg.HassAppSettingsPath);

            bool hasLenovo = HardwareReader.IsLenovoLegionWmiSupported();
            cfg.EnableHardwareSensors = DictBool(root, "enable_hardware_sensors", true);
            cfg.EnableLenovoWmi = DictBool(root, "enable_lenovo_wmi", hasLenovo) && hasLenovo;
            cfg.EnableEcModeControl = DictBool(root, "enable_ec_mode_control", hasLenovo) && hasLenovo;
            cfg.EnableSystemSensors = DictBool(root, "enable_system_sensors", true);
            cfg.EnableNetworkThroughput = DictBool(root, "enable_network_throughput", true);
            cfg.EnableMediaSync = DictBool(root, "enable_media_sync", true);
            cfg.EnableRemoteButtons = DictBool(root, "enable_remote_buttons", true);
            cfg.NetworkAdapterGuid = DictStr(root, "network_adapter_guid", "auto");

            object idsObj;
            if (root.TryGetValue("device_identifiers", out idsObj) && idsObj is IEnumerable && !(idsObj is string))
            {
                cfg.DeviceIdentifiers.Clear();
                foreach (object item in (IEnumerable)idsObj)
                {
                    string v = Convert.ToString(item).Trim();
                    if (!string.IsNullOrEmpty(v)) cfg.DeviceIdentifiers.Add(v);
                }
            }
            if (cfg.DeviceIdentifiers.Count == 0) cfg.DeviceIdentifiers.Add("winhabridge-" + cfg.DeviceSlug);

            object drvObj;
            if (root.TryGetValue("disk_drives", out drvObj) && drvObj is IEnumerable && !(drvObj is string))
            {
                cfg.DiskDrives.Clear();
                foreach (object item in (IEnumerable)drvObj)
                {
                    string v = Convert.ToString(item).Trim().Trim(':', '\\').ToUpperInvariant();
                    if (v.Length == 1 && v[0] >= 'A' && v[0] <= 'Z' && !cfg.DiskDrives.Contains(v)) cfg.DiskDrives.Add(v);
                }
            }

            object ovObj;
            if (root.TryGetValue("system_overrides", out ovObj) && ovObj is Dictionary<string, object>)
            {
                Dictionary<string, object> ovRoot = (Dictionary<string, object>)ovObj;
                foreach (KeyValuePair<string, object> kv in ovRoot)
                {
                    Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                    if (entry == null) continue;
                    Dictionary<string, string> sd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (KeyValuePair<string, object> ekv in entry)
                    {
                        if (ekv.Value != null) sd[ekv.Key] = Convert.ToString(ekv.Value);
                    }
                    cfg.SystemOverrides[kv.Key] = sd;
                }
            }

            object lanObj;
            if (root.TryGetValue("lan_mqtt", out lanObj) && lanObj is Dictionary<string, object>)
                cfg.LanMqtt = DeserializeBroker((Dictionary<string, object>)lanObj);
            object cloudObj;
            if (root.TryGetValue("cloud_mqtt", out cloudObj) && cloudObj is Dictionary<string, object>)
                cfg.CloudMqtt = DeserializeBroker((Dictionary<string, object>)cloudObj);

            object sObj;
            if (root.TryGetValue("sensors", out sObj) && sObj is IEnumerable && !(sObj is string))
            {
                cfg.Sensors.Clear();
                foreach (object item in (IEnumerable)sObj)
                {
                    Dictionary<string, object> sd = item as Dictionary<string, object>;
                    if (sd == null) continue;
                    SensorDef s = new SensorDef();
                    s.Enabled = DictBool(sd, "enabled", true); s.Id = DictStr(sd, "id");
                    s.UniqueId = DictStr(sd, "unique_id"); s.EntityId = DictStr(sd, "entity_id");
                    s.Name = DictStr(sd, "name"); s.Source = DictStr(sd, "source", "lhm");
                    s.MatchHw = DictStr(sd, "match_hw"); s.MatchGroup = DictStr(sd, "match_group");
                    s.MatchName = DictStr(sd, "match_name"); s.FallbackName = DictStr(sd, "fallback_name");
                    s.SensorId = DictStr(sd, "sensor_id"); s.Unit = DictStr(sd, "unit");
                    s.DeviceClass = DictStr(sd, "device_class"); s.StateClass = DictStr(sd, "state_class");
                    s.Icon = DictStr(sd, "icon", "mdi:gauge"); s.Decimals = DictInt(sd, "decimals", 1);
                    cfg.Sensors.Add(s);
                }
            }

            object cObj;
            if (root.TryGetValue("commands", out cObj) && cObj is IEnumerable && !(cObj is string))
            {
                cfg.Commands.Clear();
                foreach (object item in (IEnumerable)cObj)
                {
                    Dictionary<string, object> cd = item as Dictionary<string, object>;
                    if (cd == null) continue;
                    CommandDef c = new CommandDef();
                    c.Enabled = DictBool(cd, "enabled", true); c.Id = DictStr(cd, "id");
                    c.UniqueId = DictStr(cd, "unique_id"); c.EntityId = DictStr(cd, "entity_id");
                    c.Name = DictStr(cd, "name"); c.ActionType = DictStr(cd, "action_type", "run_app");
                    c.Param = DictStr(cd, "param"); c.Icon = DictStr(cd, "icon", "mdi:gesture-tap-button");
                    if (!string.IsNullOrEmpty(c.Id)) cfg.Commands.Add(c);
                }
            }
            if (cfg.Commands.Count == 0) cfg.Commands = CommandDefaults.BuildUniversalDefaults(cfg.DeviceSlug);
            return cfg;
        }

        private static BrokerConfig DeserializeBroker(Dictionary<string, object> d)
        {
            BrokerConfig b = new BrokerConfig();
            b.Enabled = DictBool(d, "enabled", false); b.Host = DictStr(d, "host");
            b.Port = DictInt(d, "port", 1883); b.Username = DictStr(d, "username");
            b.Password = DictStr(d, "password"); b.UseTls = DictBool(d, "tls", false);
            return b;
        }

        private static string DictStr(Dictionary<string, object> d, string k, string def = "")
        {
            object o;
            if (d != null && d.TryGetValue(k, out o) && o != null) return Convert.ToString(o).Trim();
            return def;
        }

        private static int DictInt(Dictionary<string, object> d, string k, int def)
        {
            object o;
            if (d != null && d.TryGetValue(k, out o) && o != null) { try { return Convert.ToInt32(o); } catch { } }
            return def;
        }

        private static bool DictBool(Dictionary<string, object> d, string k, bool def)
        {
            object o;
            if (d != null && d.TryGetValue(k, out o) && o != null) { try { return Convert.ToBoolean(o); } catch { } }
            return def;
        }

        private void GetSysMeta(AppConfig cfg, string key, string defName, out string uid, out string entityId, out string name)
        {
            string slug = cfg.DeviceSlug;
            uid = "winhabridge_" + slug + "_" + key;
            entityId = "sensor." + slug + "_" + key;
            name = defName;
            Dictionary<string, string> ov;
            if (cfg.SystemOverrides.TryGetValue(key, out ov) && ov != null)
            {
                string v;
                if (ov.TryGetValue("unique_id", out v) && !string.IsNullOrEmpty(v)) uid = v;
                if (ov.TryGetValue("entity_id", out v) && !string.IsNullOrEmpty(v)) entityId = v;
                if (ov.TryGetValue("name", out v) && !string.IsNullOrEmpty(v)) name = v;
            }
        }

        public Dictionary<string, string> SampleHardwareOnce(AppConfig cfg, List<LhmEntry> cachedLhm)
        {
            List<LhmEntry> lhmEntries = cachedLhm;
            if (lhmEntries == null)
            {
                string lhmErr;
                lhmEntries = HardwareReader.ReadLhmAll(cfg.LhmUrl, out lhmErr);
            }
            Dictionary<string, object> wmiData = new Dictionary<string, object>();
            if (cfg.EnableLenovoWmi && HardwareReader.IsLenovoLegionWmiSupported())
            {
                string wmiErr;
                wmiData = HardwareReader.ReadLenovoWmi(out wmiErr);
            }
            Dictionary<string, string> values = new Dictionary<string, string>();
            for (int i = 0; i < cfg.Sensors.Count; i++)
            {
                SensorDef s = cfg.Sensors[i];
                double? num = null;
                if (s.Source == "wmi")
                {
                    object wo;
                    if (wmiData.TryGetValue(s.MatchName, out wo) && wo != null) num = Convert.ToDouble(wo);
                }
                else num = HardwareReader.MatchLhmValue(s, lhmEntries);
                if (num.HasValue)
                {
                    string fmt = s.Decimals <= 0 ? "0" : ("0." + new string('0', s.Decimals));
                    values[s.Id] = num.Value.ToString(fmt, CultureInfo.InvariantCulture);
                }
            }
            object ecRaw;
            if (wmiData.TryGetValue("ec_mode_raw", out ecRaw) && ecRaw != null)
            {
                string modeName = HardwareReader.EcModeCodeToName(Convert.ToInt32(ecRaw));
                if (!string.IsNullOrEmpty(modeName)) values["__ec_mode__"] = modeName;
            }
            return values;
        }

        private MqttClientMini ConnectBest(AppConfig cfg, string availTopic, out string linkName)
        {
            linkName = "未连接";
            if (cfg.LanMqtt.Enabled && !string.IsNullOrEmpty(cfg.LanMqtt.Host))
            {
                MqttClientMini lan = new MqttClientMini(cfg.LanMqtt, cfg.ClientId, availTopic);
                try { lan.Connect(2500); linkName = "LAN (" + cfg.LanMqtt.Host + ":" + cfg.LanMqtt.Port + ")"; return lan; }
                catch (Exception ex) { lan.Dispose(); Log("LAN MQTT 连接失败，尝试备用链路: " + ex.Message); }
            }
            if (cfg.CloudMqtt.Enabled && !string.IsNullOrEmpty(cfg.CloudMqtt.Host))
            {
                MqttClientMini cloud = new MqttClientMini(cfg.CloudMqtt, cfg.ClientId, availTopic);
                try { cloud.Connect(5000); linkName = "Cloud TLS (" + cfg.CloudMqtt.Host + ")"; return cloud; }
                catch (Exception ex) { cloud.Dispose(); Log("Cloud TLS MQTT 连接失败: " + ex.Message); }
            }
            return null;
        }

        private void PublishSysDiscovery(MqttClientMini mqtt, AppConfig cfg, string availTopic, Dictionary<string, object> dev,
            string key, string stateId, string defName, string unit, string devClass, string stateClass, string icon, int decimals)
        {
            string uid, eid, nm;
            GetSysMeta(cfg, key, defName, out uid, out eid, out nm);
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["unique_id"] = uid;
            p["default_entity_id"] = eid;
            p["name"] = nm;
            p["state_topic"] = cfg.BaseTopic + "/state/" + stateId;
            p["availability_topic"] = availTopic;
            p["payload_available"] = "online";
            p["payload_not_available"] = "offline";
            if (!string.IsNullOrEmpty(unit)) p["unit_of_measurement"] = unit;
            if (!string.IsNullOrEmpty(devClass)) p["device_class"] = devClass;
            if (!string.IsNullOrEmpty(stateClass)) p["state_class"] = stateClass;
            if (!string.IsNullOrEmpty(icon)) p["icon"] = icon;
            if (decimals >= 0) p["suggested_display_precision"] = decimals;
            p["device"] = dev;
            mqtt.Publish(cfg.DiscoveryPrefix + "/sensor/" + cfg.DeviceName + "/" + stateId + "/config", JsonHelper.Serializer.Serialize(p), true);
        }

        private void PublishDiscovery(MqttClientMini mqtt, AppConfig cfg, string availTopic)
        {
            Dictionary<string, object> dev = new Dictionary<string, object>();
            dev["identifiers"] = cfg.DeviceIdentifiers.ToArray();
            dev["name"] = cfg.DeviceName;
            dev["manufacturer"] = "WinHaBridge";
            dev["model"] = "Windows NT " + Environment.OSVersion.Version.ToString();

            int count = 0;
            if (cfg.EnableHardwareSensors)
            {
                for (int i = 0; i < cfg.Sensors.Count; i++)
                {
                    SensorDef s = cfg.Sensors[i];
                    if (!s.Enabled) continue;
                    Dictionary<string, object> p = new Dictionary<string, object>();
                    p["unique_id"] = s.UniqueId;
                    if (!string.IsNullOrEmpty(s.EntityId)) p["default_entity_id"] = s.EntityId;
                    p["name"] = s.Name;
                    p["state_topic"] = cfg.BaseTopic + "/state/" + s.Id;
                    p["availability_topic"] = availTopic;
                    p["payload_available"] = "online";
                    p["payload_not_available"] = "offline";
                    if (!string.IsNullOrEmpty(s.Unit)) p["unit_of_measurement"] = s.Unit;
                    if (!string.IsNullOrEmpty(s.DeviceClass)) p["device_class"] = s.DeviceClass;
                    if (!string.IsNullOrEmpty(s.StateClass)) p["state_class"] = s.StateClass;
                    if (!string.IsNullOrEmpty(s.Icon)) p["icon"] = s.Icon;
                    p["suggested_display_precision"] = s.Decimals;
                    p["device"] = dev;
                    mqtt.Publish(cfg.DiscoveryPrefix + "/sensor/" + cfg.DeviceName + "/" + s.Id + "/config", JsonHelper.Serializer.Serialize(p), true);
                    count++;
                }
            }

            if (cfg.EnableLenovoWmi && cfg.EnableEcModeControl && HardwareReader.IsLenovoLegionWmiSupported())
            {
                string ecUid, ecEid, ecName;
                GetSysMeta(cfg, "ec_mode", "EC 性能档位", out ecUid, out ecEid, out ecName);
                if (!cfg.SystemOverrides.ContainsKey("ec_mode"))
                {
                    ecEid = "select." + cfg.DeviceSlug + "_ec_mode";
                }
                Dictionary<string, object> sel = new Dictionary<string, object>();
                sel["unique_id"] = ecUid;
                sel["default_entity_id"] = ecEid;
                sel["name"] = ecName;
                sel["state_topic"] = cfg.BaseTopic + "/state/ec_mode";
                sel["command_topic"] = cfg.BaseTopic + "/cmd/ec_mode";
                sel["availability_topic"] = availTopic;
                sel["payload_available"] = "online";
                sel["payload_not_available"] = "offline";
                sel["options"] = new string[] { "安静", "均衡", "狂暴", "超能", "自定义" };
                sel["icon"] = "mdi:speedometer";
                sel["device"] = dev;
                mqtt.Publish(cfg.DiscoveryPrefix + "/select/" + cfg.DeviceName + "/ec_mode/config", JsonHelper.Serializer.Serialize(sel), true);
                count++;
            }

            if (cfg.EnableSystemSensors)
            {
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "cpuload", "sys_cpuload", "CPU 负载", "%", "", "measurement", "mdi:cpu-64-bit", 0);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "memoryusage", "sys_memoryusage", "内存占用", "%", "", "measurement", "mdi:memory", 2);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "activewindow", "sys_activewindow", "当前窗口", "", "", "", "mdi:application-outline", -1);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "lastboot", "sys_lastboot", "上次启动", "", "timestamp", "", "mdi:clock-start", -1);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "clock", "sys_clock", "CPU 主频", "MHz", "frequency", "measurement", "mdi:speedometer", 0);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "net_status", "sys_net_eth", "网络状态", "", "", "", "mdi:ethernet", -1);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "volume", "sys_volume", "系统音量", "", "", "measurement", "mdi:volume-high", 0);
                count += 7;

                if (SystemHostBridge.HasBattery() || cfg.SystemOverrides.ContainsKey("battery_pct"))
                {
                    PublishSysDiscovery(mqtt, cfg, availTopic, dev, "battery_pct", "sys_battery_pct", "电池电量", "%", "battery", "measurement", "mdi:battery", 0);
                    count++;
                }

                for (int i = 0; i < cfg.DiskDrives.Count; i++)
                {
                    string dl = cfg.DiskDrives[i].ToUpperInvariant();
                    string uid, eid, nm;
                    GetSysMeta(cfg, "storage_" + dl, dl, out uid, out eid, out nm);
                    Dictionary<string, object> dk = new Dictionary<string, object>();
                    dk["unique_id"] = uid; dk["default_entity_id"] = eid; dk["name"] = nm;
                    dk["state_topic"] = cfg.BaseTopic + "/state/storage_" + dl.ToLowerInvariant();
                    dk["json_attributes_topic"] = cfg.BaseTopic + "/attrs/storage_" + dl.ToLowerInvariant();
                    dk["availability_topic"] = availTopic; dk["payload_available"] = "online"; dk["payload_not_available"] = "offline";
                    dk["icon"] = "mdi:harddisk"; dk["device"] = dev;
                    mqtt.Publish(cfg.DiscoveryPrefix + "/sensor/" + cfg.DeviceName + "/storage_" + dl.ToLowerInvariant() + "/config", JsonHelper.Serializer.Serialize(dk), true);
                    count++;
                }
            }

            if (cfg.EnableNetworkThroughput)
            {
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "host_download", "host_download", "宿主机下载", "kB/s", "data_rate", "measurement", "mdi:download-network", 1);
                PublishSysDiscovery(mqtt, cfg, availTopic, dev, "host_upload", "host_upload", "宿主机上传", "kB/s", "data_rate", "measurement", "mdi:upload-network", 1);
                count += 2;
            }

            if (cfg.EnableRemoteButtons)
            {
                for (int i = 0; i < cfg.Commands.Count; i++)
                {
                    CommandDef c = cfg.Commands[i];
                    if (!c.Enabled) continue;
                    Dictionary<string, object> btn = new Dictionary<string, object>();
                    btn["unique_id"] = c.UniqueId;
                    if (!string.IsNullOrEmpty(c.EntityId)) btn["default_entity_id"] = c.EntityId;
                    btn["name"] = c.Name;
                    btn["command_topic"] = cfg.BaseTopic + "/cmd/btn/" + c.Id;
                    btn["payload_press"] = "PRESS";
                    btn["availability_topic"] = availTopic;
                    btn["payload_available"] = "online";
                    btn["payload_not_available"] = "offline";
                    btn["icon"] = string.IsNullOrEmpty(c.Icon) ? "mdi:gesture-tap-button" : c.Icon;
                    btn["device"] = dev;
                    mqtt.Publish(cfg.DiscoveryPrefix + "/button/" + cfg.DeviceName + "/" + c.Id + "/config", JsonHelper.Serializer.Serialize(btn), true);
                    count++;
                }
            }

            ActiveSensorCount = count;
            Log("已发布 " + count + " 个 HA MQTT 发现实体" + (cfg.EnableMediaSync ? "（另含 media_player 音乐同步）" : ""));
        }

        private void PublishDisks(MqttClientMini mqtt, AppConfig cfg)
        {
            for (int i = 0; i < cfg.DiskDrives.Count; i++)
            {
                string dl = cfg.DiskDrives[i].ToUpperInvariant();
                try
                {
                    DriveInfo di = new DriveInfo(dl);
                    if (!di.IsReady || di.TotalSize <= 0) continue;
                    double totalMb = Math.Round(di.TotalSize / 1048576.0, 0);
                    double availMb = Math.Round(di.AvailableFreeSpace / 1048576.0, 0);
                    double usedMb = totalMb - availMb;
                    int availPct = (int)Math.Round(di.AvailableFreeSpace * 100.0 / di.TotalSize);
                    int usedPct = 100 - availPct;
                    Dictionary<string, object> attrs = new Dictionary<string, object>();
                    attrs["Name"] = dl; attrs["Label"] = string.IsNullOrEmpty(di.VolumeLabel) ? "-" : di.VolumeLabel;
                    attrs["FileSystem"] = di.DriveFormat; attrs["TotalSizeMB"] = totalMb;
                    attrs["AvailableSpaceMB"] = availMb; attrs["UsedSpaceMB"] = usedMb;
                    attrs["AvailableSpacePercentage"] = availPct; attrs["UsedSpacePercentage"] = usedPct;
                    string low = dl.ToLowerInvariant();
                    mqtt.Publish(cfg.BaseTopic + "/state/storage_" + low, dl, true);
                    mqtt.Publish(cfg.BaseTopic + "/attrs/storage_" + low, JsonHelper.Serializer.Serialize(attrs), true);
                }
                catch (Exception ex) { Log(dl + " 盘读取失败: " + ex.Message); }
            }
        }

        private void WorkerLoop()
        {
            MqttClientMini mqtt = null;
            DateTime lastSample = DateTime.MinValue, lastMedia = DateTime.MinValue, lastDisk = DateTime.MinValue, lastLanProbe = DateTime.UtcNow;
            string lastTrackKey = "", lastThumbHash = "", currentLink = "未连接";
            int lastPubVol = -1;
            bool pubBoot = false;
            SystemHostBridge.GetCpuLoadPercent();
            string dummySt, dummyNic; double dummyD, dummyU;
            SystemHostBridge.GetNetworkStatusAndSpeed(GetConfigSnapshot().NetworkAdapterGuid, out dummySt, out dummyD, out dummyU, out dummyNic);
            Log("WinHaBridge 后台采集线程已启动 (LenovoWMI=" + HardwareReader.IsLenovoLegionWmiSupported() + ")");

            while (!_stopRequested)
            {
                AppConfig cfg = GetConfigSnapshot();
                string availTopic = cfg.BaseTopic + "/availability";
                string cmdEcTopic = cfg.BaseTopic + "/cmd/ec_mode";
                string cmdBtnPrefix = cfg.BaseTopic + "/cmd/btn/";
                string mpStateTopic = "hass.agent/media_player/" + cfg.DeviceName + "/state";
                string mpThumbTopic = "hass.agent/media_player/" + cfg.DeviceName + "/thumbnail";
                string mpCmdTopic = "hass.agent/media_player/" + cfg.DeviceName + "/cmd";

                try
                {
                    if (_forceReconnect)
                    {
                        _forceReconnect = false; pubBoot = false; lastThumbHash = ""; lastTrackKey = ""; lastPubVol = -1;
                        if (mqtt != null) { mqtt.DisconnectClean(); mqtt = null; }
                    }

                    if (mqtt != null && currentLink.StartsWith("Cloud") && cfg.LanMqtt.Enabled && (DateTime.UtcNow - lastLanProbe).TotalSeconds >= 60)
                    {
                        lastLanProbe = DateTime.UtcNow;
                        try
                        {
                            using (TcpClient probe = new TcpClient())
                            {
                                IAsyncResult ar = probe.BeginConnect(cfg.LanMqtt.Host, cfg.LanMqtt.Port, null, null);
                                if (ar.AsyncWaitHandle.WaitOne(1200, false))
                                {
                                    probe.EndConnect(ar);
                                    Log("检测到局域网 MQTT 恢复，切回 LAN 优先链路");
                                    mqtt.DisconnectClean(); mqtt = null;
                                }
                            }
                        }
                        catch { }
                    }

                    if (mqtt == null || !mqtt.IsConnected)
                    {
                        ActiveLink = "连接中..."; RaiseStatus();
                        mqtt = ConnectBest(cfg, availTopic, out currentLink);
                        if (mqtt == null)
                        {
                            ErrorCount++; ActiveLink = "未连接（5s 后重试）"; RaiseStatus();
                            for (int i = 0; i < 10 && !_stopRequested; i++) Thread.Sleep(500);
                            continue;
                        }
                        ActiveLink = currentLink;
                        mqtt.Publish(availTopic, "online", true);
                        if (cfg.EnableLenovoWmi && cfg.EnableEcModeControl && HardwareReader.IsLenovoLegionWmiSupported()) mqtt.Subscribe(cmdEcTopic);
                        if (cfg.EnableRemoteButtons) mqtt.Subscribe(cmdBtnPrefix + "#");
                        if (cfg.EnableMediaSync) mqtt.Subscribe(mpCmdTopic);
                        Log("MQTT 已连接: " + currentLink);
                        pubBoot = false; lastThumbHash = ""; lastTrackKey = ""; lastPubVol = -1;
                        _forceDiscover = true; _forceSync = true; _forceMediaNow = true;
                    }

                    if (_forceDiscover) { _forceDiscover = false; PublishDiscovery(mqtt, cfg, availTopic); }

                    if (_forceSync || (DateTime.UtcNow - lastSample).TotalSeconds >= cfg.IntervalSeconds)
                    {
                        _forceSync = false; lastSample = DateTime.UtcNow;
                        string lhmErr;
                        List<LhmEntry> lhmEntries = HardwareReader.ReadLhmAll(cfg.LhmUrl, out lhmErr);
                        if (cfg.EnableHardwareSensors)
                        {
                            Dictionary<string, string> vals = SampleHardwareOnce(cfg, lhmEntries);
                            lock (_lock) { foreach (KeyValuePair<string, string> kv in vals) LiveValues[kv.Key] = kv.Value; }
                            for (int i = 0; i < cfg.Sensors.Count; i++)
                            {
                                SensorDef s = cfg.Sensors[i];
                                if (!s.Enabled) continue;
                                string val;
                                if (vals.TryGetValue(s.Id, out val)) mqtt.Publish(cfg.BaseTopic + "/state/" + s.Id, val, false);
                            }
                            string ecName;
                            if (cfg.EnableLenovoWmi && cfg.EnableEcModeControl && vals.TryGetValue("__ec_mode__", out ecName))
                            {
                                LastEcMode = ecName;
                                mqtt.Publish(cfg.BaseTopic + "/state/ec_mode", ecName, true);
                            }
                        }

                        if (cfg.EnableSystemSensors || cfg.EnableNetworkThroughput)
                        {
                            string netSt, nicNm; double downKB, upKB;
                            SystemHostBridge.GetNetworkStatusAndSpeed(cfg.NetworkAdapterGuid, out netSt, out downKB, out upKB, out nicNm);
                            LastDownKBps = downKB; LastUpKBps = upKB; LastNicName = nicNm;

                            if (cfg.EnableSystemSensors)
                            {
                                mqtt.Publish(cfg.BaseTopic + "/state/sys_cpuload", SystemHostBridge.GetCpuLoadPercent().ToString(CultureInfo.InvariantCulture), false);
                                mqtt.Publish(cfg.BaseTopic + "/state/sys_memoryusage", SystemHostBridge.GetMemoryUsagePercent().ToString("0.00", CultureInfo.InvariantCulture), false);
                                mqtt.Publish(cfg.BaseTopic + "/state/sys_activewindow", SystemHostBridge.GetActiveWindowTitle(), false);
                                int clk = SystemHostBridge.GetCpuClockMhz(lhmEntries);
                                if (clk > 0) mqtt.Publish(cfg.BaseTopic + "/state/sys_clock", clk.ToString(CultureInfo.InvariantCulture), false);
                                if (SystemHostBridge.HasBattery() || cfg.SystemOverrides.ContainsKey("battery_pct"))
                                    mqtt.Publish(cfg.BaseTopic + "/state/sys_battery_pct", SystemHostBridge.GetBatteryPercent().ToString(CultureInfo.InvariantCulture), false);
                                mqtt.Publish(cfg.BaseTopic + "/state/sys_net_eth", netSt, false);
                                int vol; bool muted;
                                if (SystemHostBridge.GetAudioStatus(out vol, out muted))
                                {
                                    LastVolume = vol; LastMuted = muted;
                                    mqtt.Publish(cfg.BaseTopic + "/state/sys_volume", vol.ToString(CultureInfo.InvariantCulture), false);
                                }
                                if (!pubBoot)
                                {
                                    mqtt.Publish(cfg.BaseTopic + "/state/sys_lastboot", SystemHostBridge.GetLastBootIsoUtc(), true);
                                    pubBoot = true;
                                }
                            }
                            if (cfg.EnableNetworkThroughput)
                            {
                                mqtt.Publish(cfg.BaseTopic + "/state/host_download", downKB.ToString("0.0", CultureInfo.InvariantCulture), false);
                                mqtt.Publish(cfg.BaseTopic + "/state/host_upload", upKB.ToString("0.0", CultureInfo.InvariantCulture), false);
                            }
                        }

                        LastPublishText = DateTime.Now.ToString("HH:mm:ss");
                        RaiseStatus();
                    }

                    if (cfg.EnableSystemSensors && (lastDisk == DateTime.MinValue || (DateTime.UtcNow - lastDisk).TotalSeconds >= 60))
                    {
                        lastDisk = DateTime.UtcNow;
                        PublishDisks(mqtt, cfg);
                    }

                    if (cfg.EnableMediaSync && (_forceMediaNow || (DateTime.UtcNow - lastMedia).TotalSeconds >= 2.0))
                    {
                        _forceMediaNow = false; lastMedia = DateTime.UtcNow;
                        try
                        {
                            MediaSnapshot ms = SystemHostBridge.ReadMediaSnapshot(lastTrackKey);
                            Dictionary<string, object> mp = new Dictionary<string, object>();
                            mp["state"] = ms.State; mp["volume"] = ms.Volume; mp["muted"] = ms.Muted;
                            mp["albumartist"] = ms.AlbumArtist; mp["albumtitle"] = ms.AlbumTitle;
                            mp["artist"] = ms.Artist; mp["title"] = ms.Title;
                            mp["duration"] = ms.DurationSec; mp["currentposition"] = ms.PositionSec;
                            mqtt.Publish(mpStateTopic, JsonHelper.Serializer.Serialize(mp), false);
                            if (!string.IsNullOrEmpty(ms.TrackKey)) lastTrackKey = ms.TrackKey;
                            if (ms.ThumbnailBytes != null && ms.ThumbnailBytes.Length > 0 && ms.ThumbnailHash != lastThumbHash)
                            {
                                lastThumbHash = ms.ThumbnailHash;
                                mqtt.PublishBytes(mpThumbTopic, ms.ThumbnailBytes, false);
                            }
                            LastVolume = ms.Volume; LastMuted = ms.Muted;
                            if (cfg.EnableSystemSensors && ms.Volume != lastPubVol)
                            {
                                lastPubVol = ms.Volume;
                                mqtt.Publish(cfg.BaseTopic + "/state/sys_volume", ms.Volume.ToString(CultureInfo.InvariantCulture), false);
                            }
                            if (ms.State == "playing") LastMediaSummary = "正在播放: " + (string.IsNullOrEmpty(ms.Title) ? "未知曲目" : ms.Title);
                            else if (ms.State == "paused") LastMediaSummary = "已暂停: " + (string.IsNullOrEmpty(ms.Title) ? "未知曲目" : ms.Title);
                            else LastMediaSummary = "空闲";
                            RaiseStatus();
                        }
                        catch (Exception mex) { Log("媒体同步异常: " + mex.Message); }
                    }

                    mqtt.PingIfNeeded();
                    mqtt.PollIncoming(400, delegate(string topic, string payload, bool retain)
                    {
                        if (retain) return;
                        if (string.Equals(topic, cmdEcTopic, StringComparison.Ordinal) && cfg.EnableLenovoWmi && cfg.EnableEcModeControl)
                        {
                            uint? code = HardwareReader.EcModeNameToCode(payload);
                            if (code.HasValue)
                            {
                                string werr;
                                if (HardwareReader.SetLenovoEcMode(code.Value, out werr))
                                {
                                    Log("HA 切换 EC 档位 -> " + payload + " (" + code.Value + ")");
                                    LastEcMode = payload.Trim();
                                    mqtt.Publish(cfg.BaseTopic + "/state/ec_mode", LastEcMode, true);
                                    _forceSync = true;
                                }
                                else { ErrorCount++; Log("切换 EC 档位失败: " + werr); }
                            }
                        }
                        else if (cfg.EnableRemoteButtons && topic.StartsWith(cmdBtnPrefix, StringComparison.Ordinal))
                        {
                            string btnId = topic.Substring(cmdBtnPrefix.Length).Trim();
                            CommandDef found = null;
                            for (int i = 0; i < cfg.Commands.Count; i++)
                            {
                                if (cfg.Commands[i].Enabled && string.Equals(cfg.Commands[i].Id, btnId, StringComparison.OrdinalIgnoreCase))
                                { found = cfg.Commands[i].Clone(); break; }
                            }
                            if (found != null)
                            {
                                Log("HA 触发远程按钮: " + found.Name);
                                ThreadPool.QueueUserWorkItem(delegate
                                {
                                    string det;
                                    bool ok = CommandExecutor.Execute(found, out det);
                                    if (!ok) { ErrorCount++; Log("按钮执行失败 [" + found.Name + "]: " + det); }
                                    else Log("按钮执行完成 [" + found.Name + "]: " + det);
                                });
                            }
                        }
                        else if (cfg.EnableMediaSync && string.Equals(topic, mpCmdTopic, StringComparison.Ordinal))
                        {
                            try
                            {
                                Dictionary<string, object> md = JsonHelper.Serializer.Deserialize<Dictionary<string, object>>(payload);
                                if (md != null)
                                {
                                    string mc = DictStr(md, "command");
                                    object dv = null; md.TryGetValue("data", out dv);
                                    Log("HA 媒体控制 [" + mc + "]: " + SystemHostBridge.HandleMediaCommand(mc, dv));
                                    _forceMediaNow = true;
                                }
                            }
                            catch (Exception cex) { Log("媒体控制解析失败: " + cex.Message); }
                        }
                    });
                }
                catch (Exception ex)
                {
                    ErrorCount++; Log("采集/MQTT 循环异常: " + ex.Message);
                    if (mqtt != null) { mqtt.Dispose(); mqtt = null; }
                    ActiveLink = "已断开（重连中）"; RaiseStatus();
                    for (int i = 0; i < 6 && !_stopRequested; i++) Thread.Sleep(500);
                }
            }
            if (mqtt != null) mqtt.DisconnectClean();
            ActiveLink = "已停止"; Log("后台线程已退出");
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly AgentEngine _engine;
        private readonly NotifyIcon _tray;
        private readonly Icon _appIcon;
        private readonly string _showFlagPath;
        private readonly System.Windows.Forms.Timer _wakeTimer;
        private bool _allowClose;

        private CheckBox _chkHwSensors, _chkWmi, _chkEcCtrl, _chkSysSensors, _chkNetSpeed, _chkMediaSync, _chkRemoteBtns, _chkAutostart;
        private Label _lblOvDev, _lblOvLink, _lblOvCount, _lblOvMedia, _lblOvNet, _lblOvEc, _lblOvErr;
        private DataGridView _cmdGrid, _grid;
        private List<CommandDef> _editCommands;
        private List<SensorDef> _editSensors;

        private CheckBox _chkLanEnabled, _chkLanTls, _chkCloudEnabled, _chkCloudTls;
        private TextBox _txtLanHost, _txtLanUser, _txtLanPass, _txtCloudHost, _txtCloudUser, _txtCloudPass;
        private NumericUpDown _numLanPort, _numCloudPort, _numInterval;
        private TextBox _txtDeviceName, _txtBaseTopic, _txtPrefix, _txtLhmUrl, _txtNicGuid, _txtDisks, _txtLog;
        private Label _lblLink, _lblLastPub, _lblCount, _lblErr;

        public MainForm(AgentEngine engine, bool startMinimized, string showFlagPath)
        {
            _engine = engine; _showFlagPath = showFlagPath; _appIcon = CreateAppIcon();
            Text = "WinHaBridge — 通用 Windows HA 遥测与控制";
            Icon = _appIcon; Size = new Size(940, 650); MinimumSize = new Size(820, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);

            BuildUi();
            LoadConfigToUi(_engine.GetConfigSnapshot());

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("打开设置界面", null, delegate { ShowFromTray(); });
            menu.Items.Add("立即同步到 HA", null, delegate { _engine.TriggerSyncNow(); });
            menu.Items.Add("打开配置目录", null, delegate { OpenBaseDir(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出程序", null, delegate { ExitApp(); });

            _tray = new NotifyIcon { Icon = _appIcon, Text = "WinHaBridge", ContextMenuStrip = menu, Visible = true };
            _tray.DoubleClick += delegate { ShowFromTray(); };

            _engine.StatusChanged += delegate { SafeBeginInvoke(RefreshStatus); };
            _engine.LogAdded += delegate(string line) { SafeBeginInvoke(delegate { AppendLogLine(line); }); };

            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (!_allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };

            if (startMinimized) { WindowState = FormWindowState.Minimized; ShowInTaskbar = false; Load += delegate { Hide(); }; }
            RefreshStatus(); LoadLogTail();

            _wakeTimer = new System.Windows.Forms.Timer { Interval = 300 };
            _wakeTimer.Tick += delegate
            {
                try
                {
                    if (!string.IsNullOrEmpty(_showFlagPath) && File.Exists(_showFlagPath))
                    {
                        try { File.Delete(_showFlagPath); } catch { }
                        ShowFromTrayCore(true);
                    }
                }
                catch { }
            };
            _wakeTimer.Start();
        }

        private static Icon CreateAppIcon()
        {
            try
            {
                Icon embedded = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (embedded != null) return embedded;
            }
            catch { }

            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    int d = 12;
                    gp.AddArc(1, 1, d, d, 180, 90);
                    gp.AddArc(31 - d, 1, d, d, 270, 90);
                    gp.AddArc(31 - d, 31 - d, d, d, 0, 90);
                    gp.AddArc(1, 31 - d, d, d, 90, 90);
                    gp.CloseFigure();
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(245, 245, 247))) g.FillPath(bg, gp);
                    using (Pen border = new Pen(Color.FromArgb(209, 213, 219), 1.2f)) g.DrawPath(border, gp);
                }
                using (Pen p = new Pen(Color.FromArgb(28, 28, 30), 2.4f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new PointF[] { new PointF(6f, 16.5f), new PointF(10f, 16.5f), new PointF(13f, 9.5f), new PointF(17f, 22.5f), new PointF(20f, 16.5f), new PointF(22.5f, 16.5f) });
                }
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(48, 209, 88)))
                {
                    g.FillEllipse(dot, 24.0f, 14.3f, 4.4f, 4.4f);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        private void SafeBeginInvoke(Action act) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(act); } catch { } }
        public void ShowFromTray() { SafeBeginInvoke(delegate { ShowFromTrayCore(false); }); }

        private void ShowFromTrayCore(bool logWake)
        {
            ShowInTaskbar = true; Visible = true; Show(); WindowState = FormWindowState.Normal;
            Activate(); BringToFront(); TopMost = true; TopMost = false;
            RefreshLiveGridValues(); RefreshStatus(); LoadLogTail();
            if (logWake) _engine.Log("已从托盘唤醒配置窗口 (Visible=" + Visible + ", State=" + WindowState + ")");
        }

        private void ExitApp()
        {
            _allowClose = true;
            if (_wakeTimer != null) { _wakeTimer.Stop(); _wakeTimer.Dispose(); }
            _tray.Visible = false; _engine.Stop(); Close(); Application.Exit();
        }

        private void OpenBaseDir() { try { Process.Start("explorer.exe", _engine.BaseDir); } catch { } }

        private void BuildUi()
        {
            TabControl tabs = new TabControl { Dock = DockStyle.Fill };
            TabPage tabOv = new TabPage("总览与开关");
            TabPage tabCmd = new TabPage("远程控制");
            TabPage tabSens = new TabPage("传感器管理");
            TabPage tabConnLog = new TabPage("连接与日志");
            BuildOverviewTab(tabOv); BuildCommandTab(tabCmd); BuildSensorTab(tabSens); BuildConnLogTab(tabConnLog);
            tabs.TabPages.AddRange(new TabPage[] { tabOv, tabCmd, tabSens, tabConnLog });
            Controls.Add(tabs);
        }

        private void BuildOverviewTab(TabPage tab)
        {
            tab.Padding = new Padding(16);
            bool hasLenovo = HardwareReader.IsLenovoLegionWmiSupported();

            GroupBox gStatus = new GroupBox { Text = "实时运行状态", Dock = DockStyle.Top, Height = 122 };
            _lblOvDev = new Label { Text = "设备: -", Left = 18, Top = 26, Width = 380, Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold) };
            _lblOvCount = new Label { Text = "已同步 HA 实体: 0", Left = 420, Top = 26, Width = 240 };
            _lblOvErr = new Label { Text = "错误数: 0", Left = 680, Top = 26, Width = 160 };
            _lblOvLink = new Label { Text = "链路: 未连接", Left = 18, Top = 56, Width = 380 };
            _lblOvNet = new Label { Text = "实时网速: -", Left = 420, Top = 56, Width = 400 };
            _lblOvMedia = new Label { Text = "媒体状态: 空闲", Left = 18, Top = 86, Width = 380 };
            _lblOvEc = new Label { Text = hasLenovo ? "EC 性能档位: -" : "主板扩展: 通用模式（无联想 WMI）", Left = 420, Top = 86, Width = 400 };
            gStatus.Controls.AddRange(new Control[] { _lblOvDev, _lblOvCount, _lblOvErr, _lblOvLink, _lblOvNet, _lblOvMedia, _lblOvEc });

            GroupBox gMod = new GroupBox { Text = "功能模块开关（任意 Windows 10/11 通用，改完点“保存并同步到 HA”）", Dock = DockStyle.Top, Height = 276 };
            _chkHwSensors = new CheckBox { Text = "硬件传感器（自动识别 CPU / 显卡 / 显存 / NVMe 硬盘 / 内存 / 电池功耗）", Left = 20, Top = 28, AutoSize = true };
            _chkWmi = new CheckBox { Text = hasLenovo ? "联想拯救者双风扇转速（已检测到 Lenovo WMI）" : "联想拯救者双风扇转速（当前主板未检测到，已自动禁用）", Left = 20, Top = 60, AutoSize = true, Enabled = hasLenovo };
            _chkEcCtrl = new CheckBox { Text = hasLenovo ? "HA 切换 EC 性能档位（安静 / 均衡 / 狂暴 / 超能 / 自定义）" : "HA 切换 EC 性能档位（当前主板未检测到，已自动禁用）", Left = 20, Top = 92, AutoSize = true, Enabled = hasLenovo };
            _chkSysSensors = new CheckBox { Text = "系统基础状态与指定本地盘空间（CPU/内存/窗口/主频/电量/网卡/音量/磁盘）", Left = 20, Top = 124, AutoSize = true };
            _chkNetSpeed = new CheckBox { Text = "宿主机实时上下行网速（自动识别活跃物理网卡，跳过虚拟网卡）", Left = 20, Top = 156, AutoSize = true };
            _chkMediaSync = new CheckBox { Text = "音乐播放同步与控制（media_player，含歌名 / 封面 / 音量控制）", Left = 20, Top = 188, AutoSize = true };
            _chkRemoteBtns = new CheckBox { Text = "远程控制按钮（锁屏、静音、息屏、睡眠、重启、关机及自定义按钮）", Left = 20, Top = 220, AutoSize = true };
            _chkAutostart = new CheckBox { Text = "登录 Windows 时自动在右下角托盘运行", Left = 20, Top = 248, AutoSize = true };
            gMod.Controls.AddRange(new Control[] { _chkHwSensors, _chkWmi, _chkEcCtrl, _chkSysSensors, _chkNetSpeed, _chkMediaSync, _chkRemoteBtns, _chkAutostart });

            FlowLayoutPanel bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(0, 10, 0, 0) };
            Button btnSave = new Button { Text = "保存并同步到 HA", Width = 148, Height = 34, BackColor = Color.FromArgb(10, 132, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnSave.FlatAppearance.BorderSize = 0; btnSave.Click += delegate { SaveUiToEngine(); };
            Button btnAuto = new Button { Text = "自动识别本机硬件", Width = 140, Height = 34 };
            btnAuto.Click += delegate { AutoDetectAndFillSensors(); };
            Button btnImp = new Button { Text = "从 HASS.Agent 导入", Width = 150, Height = 34 };
            btnImp.Click += delegate { ImportLegacyHassAgent(); };
            Button btnRef = new Button { Text = "立即刷新", Width = 96, Height = 34 };
            btnRef.Click += delegate { _engine.TriggerSyncNow(); };
            Button btnDir = new Button { Text = "打开配置目录", Width = 110, Height = 34 };
            btnDir.Click += delegate { OpenBaseDir(); };
            bar.Controls.AddRange(new Control[] { btnSave, btnAuto, btnImp, btnRef, btnDir });

            Label tip = new Label
            {
                Dock = DockStyle.Top, Height = 48, ForeColor = Color.FromArgb(90, 90, 95), Padding = new Padding(4, 12, 4, 4),
                Text = "桌面模式关闭窗口自动缩回托盘不断数据；服务器可加 --headless 参数无窗口后台运行（约 25-35 MB 内存）。"
            };
            tab.Controls.Add(tip); tab.Controls.Add(bar); tab.Controls.Add(gMod); tab.Controls.Add(gStatus);
        }

        private void BuildCommandTab(TabPage tab)
        {
            tab.Padding = new Padding(10);
            FlowLayoutPanel top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
            Button btnAdd = new Button { Text = "新增自定义按钮", Width = 125, Height = 28 }; btnAdd.Click += delegate { AddCustomCommand(); };
            Button btnEdit = new Button { Text = "编辑", Width = 70, Height = 28 }; btnEdit.Click += delegate { EditSelectedCommand(); };
            Button btnDel = new Button { Text = "删除", Width = 70, Height = 28 }; btnDel.Click += delegate { DeleteSelectedCommand(); };
            Button btnTest = new Button { Text = "测试执行", Width = 90, Height = 28 }; btnTest.Click += delegate { TestSelectedCommand(); };
            Button btnSave = new Button { Text = "保存并同步 HA", Width = 130, Height = 28, BackColor = Color.FromArgb(10, 132, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnSave.FlatAppearance.BorderSize = 0; btnSave.Click += delegate { SaveUiToEngine(); };
            top.Controls.AddRange(new Control[] { btnAdd, btnEdit, btnDel, btnTest, btnSave });

            _cmdGrid = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window };
            _cmdGrid.Columns.AddRange(new DataGridViewColumn[] {
                new DataGridViewCheckBoxColumn { HeaderText = "启用", FillWeight = 38 },
                new DataGridViewTextBoxColumn { HeaderText = "按钮名称", FillWeight = 110 },
                new DataGridViewTextBoxColumn { HeaderText = "动作类型", FillWeight = 100, ReadOnly = true },
                new DataGridViewTextBoxColumn { HeaderText = "参数（命令或按键）", FillWeight = 155, ReadOnly = true },
                new DataGridViewTextBoxColumn { HeaderText = "HA 实体 ID", FillWeight = 150, ReadOnly = true }
            });
            tab.Controls.Add(_cmdGrid); tab.Controls.Add(top);
        }

        private void BuildSensorTab(TabPage tab)
        {
            tab.Padding = new Padding(8);
            FlowLayoutPanel top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40 };
            Button btnLive = new Button { Text = "刷新实时值", Width = 100, Height = 28 }; btnLive.Click += delegate { RefreshLiveGridValues(); };
            Button btnAuto = new Button { Text = "一键自动推荐", Width = 115, Height = 28 }; btnAuto.Click += delegate { AutoDetectAndFillSensors(); };
            Button btnScan = new Button { Text = "扫描全部 LHM 传感器", Width = 155, Height = 28 }; btnScan.Click += delegate { ScanLhmAndAppend(); };
            Button btnSave = new Button { Text = "保存并同步 HA", Width = 130, Height = 28, BackColor = Color.FromArgb(10, 132, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnSave.FlatAppearance.BorderSize = 0; btnSave.Click += delegate { SaveUiToEngine(); };
            top.Controls.AddRange(new Control[] { btnLive, btnAuto, btnScan, btnSave });

            _grid = new DataGridView { Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window };
            _grid.Columns.AddRange(new DataGridViewColumn[] {
                new DataGridViewCheckBoxColumn { HeaderText = "启用", FillWeight = 42 },
                new DataGridViewTextBoxColumn { HeaderText = "显示名称", FillWeight = 120 },
                new DataGridViewTextBoxColumn { HeaderText = "HA Entity ID", FillWeight = 155, ReadOnly = true },
                new DataGridViewTextBoxColumn { HeaderText = "来源", FillWeight = 45, ReadOnly = true },
                new DataGridViewTextBoxColumn { HeaderText = "传感器匹配", FillWeight = 190, ReadOnly = true },
                new DataGridViewTextBoxColumn { HeaderText = "单位", FillWeight = 42, ReadOnly = true },
                new DataGridViewTextBoxColumn { HeaderText = "当前值", FillWeight = 66, ReadOnly = true }
            });
            tab.Controls.Add(_grid); tab.Controls.Add(top);
        }

        private void BuildConnLogTab(TabPage tab)
        {
            tab.Padding = new Padding(10);
            TableLayoutPanel main = new TableLayoutPanel { Dock = DockStyle.Top, Height = 192, ColumnCount = 2 };
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            GroupBox gLan = new GroupBox { Text = "局域网 MQTT（优先）", Dock = DockStyle.Fill };
            _chkLanEnabled = new CheckBox { Text = "启用 LAN MQTT", Left = 14, Top = 22, AutoSize = true };
            _chkLanTls = new CheckBox { Text = "TLS", Left = 180, Top = 22, AutoSize = true };
            _txtLanHost = new TextBox { Left = 68, Top = 49, Width = 220 };
            _numLanPort = new NumericUpDown { Left = 336, Top = 49, Width = 68, Minimum = 1, Maximum = 65535, Value = 1883 };
            _txtLanUser = new TextBox { Left = 68, Top = 81, Width = 336 };
            _txtLanPass = new TextBox { Left = 68, Top = 113, Width = 336, UseSystemPasswordChar = true };
            Button btnTestLan = new Button { Text = "测试 LAN 连接", Left = 68, Top = 145, Width = 120, Height = 26 };
            btnTestLan.Click += delegate
            {
                BrokerConfig b = ReadLanBroker();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string res; try { res = AgentEngine.TestBroker(b, "winhabridge-test-lan"); } catch (Exception ex) { res = "失败: " + ex.Message; }
                    SafeBeginInvoke(delegate { MessageBox.Show(this, res, "LAN MQTT 测试", MessageBoxButtons.OK, MessageBoxIcon.Information); });
                });
            };
            gLan.Controls.AddRange(new Control[] {
                _chkLanEnabled, _chkLanTls,
                new Label { Text = "地址:", Left = 14, Top = 52, Width = 50 }, _txtLanHost,
                new Label { Text = "端口:", Left = 296, Top = 52, Width = 38 }, _numLanPort,
                new Label { Text = "用户:", Left = 14, Top = 84, Width = 50 }, _txtLanUser,
                new Label { Text = "密码:", Left = 14, Top = 116, Width = 50 }, _txtLanPass, btnTestLan
            });

            GroupBox gCloud = new GroupBox { Text = "公网 Cloud TLS MQTT（备用）", Dock = DockStyle.Fill };
            _chkCloudEnabled = new CheckBox { Text = "启用公网备用", Left = 14, Top = 22, AutoSize = true };
            _chkCloudTls = new CheckBox { Text = "TLS", Left = 180, Top = 22, AutoSize = true };
            _txtCloudHost = new TextBox { Left = 68, Top = 49, Width = 220 };
            _numCloudPort = new NumericUpDown { Left = 336, Top = 49, Width = 68, Minimum = 1, Maximum = 65535, Value = 8883 };
            _txtCloudUser = new TextBox { Left = 68, Top = 81, Width = 336 };
            _txtCloudPass = new TextBox { Left = 68, Top = 113, Width = 336, UseSystemPasswordChar = true };
            Button btnTestCloud = new Button { Text = "测试公网连接", Left = 68, Top = 145, Width = 120, Height = 26 };
            btnTestCloud.Click += delegate
            {
                BrokerConfig b = ReadCloudBroker();
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string res; try { res = AgentEngine.TestBroker(b, "winhabridge-test-cloud"); } catch (Exception ex) { res = "失败: " + ex.Message; }
                    SafeBeginInvoke(delegate { MessageBox.Show(this, res, "公网 MQTT 测试", MessageBoxButtons.OK, MessageBoxIcon.Information); });
                });
            };
            gCloud.Controls.AddRange(new Control[] {
                _chkCloudEnabled, _chkCloudTls,
                new Label { Text = "地址:", Left = 14, Top = 52, Width = 50 }, _txtCloudHost,
                new Label { Text = "端口:", Left = 296, Top = 52, Width = 38 }, _numCloudPort,
                new Label { Text = "用户:", Left = 14, Top = 84, Width = 50 }, _txtCloudUser,
                new Label { Text = "密码:", Left = 14, Top = 116, Width = 50 }, _txtCloudPass, btnTestCloud
            });
            main.Controls.Add(gLan, 0, 0); main.Controls.Add(gCloud, 1, 0);

            GroupBox gGen = new GroupBox { Text = "高级参数", Dock = DockStyle.Top, Height = 94 };
            _txtDeviceName = new TextBox { Left = 72, Top = 23, Width = 110 };
            _txtBaseTopic = new TextBox { Left = 244, Top = 23, Width = 130 };
            _txtPrefix = new TextBox { Left = 428, Top = 23, Width = 120 };
            _numInterval = new NumericUpDown { Left = 626, Top = 23, Width = 62, Minimum = 2, Maximum = 300, Value = 5 };
            _txtLhmUrl = new TextBox { Left = 82, Top = 55, Width = 250 };
            _txtNicGuid = new TextBox { Left = 428, Top = 55, Width = 230 };
            _txtDisks = new TextBox { Left = 735, Top = 55, Width = 90 };
            gGen.Controls.AddRange(new Control[] {
                new Label { Text = "设备名:", Left = 14, Top = 26, Width = 55 }, _txtDeviceName,
                new Label { Text = "Topic:", Left = 195, Top = 26, Width = 45 }, _txtBaseTopic,
                new Label { Text = "前缀:", Left = 386, Top = 26, Width = 40 }, _txtPrefix,
                new Label { Text = "间隔(秒):", Left = 562, Top = 26, Width = 62 }, _numInterval,
                new Label { Text = "LHM 接口:", Left = 14, Top = 58, Width = 65 }, _txtLhmUrl,
                new Label { Text = "网卡(auto/GUID):", Left = 340, Top = 58, Width = 86 }, _txtNicGuid,
                new Label { Text = "盘符(C,D):", Left = 668, Top = 58, Width = 66 }, _txtDisks
            });

            FlowLayoutPanel btns = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 6, 0, 0) };
            Button btnSave = new Button { Text = "保存并重连 MQTT", Width = 140, Height = 26, BackColor = Color.FromArgb(10, 132, 255), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            btnSave.FlatAppearance.BorderSize = 0; btnSave.Click += delegate { SaveUiToEngine(); };
            Button btnRef = new Button { Text = "刷新日志", Width = 84, Height = 26 }; btnRef.Click += delegate { LoadLogTail(); };
            _lblLink = new Label { Text = "链路: -", AutoSize = true, Padding = new Padding(10, 6, 6, 0) };
            _lblLastPub = new Label { Text = "上报: -", AutoSize = true, Padding = new Padding(6, 6, 6, 0) };
            _lblCount = new Label { Text = "实体: 0", AutoSize = true, Padding = new Padding(6, 6, 6, 0) };
            _lblErr = new Label { Text = "错误: 0", AutoSize = true, Padding = new Padding(6, 6, 6, 0) };
            btns.Controls.AddRange(new Control[] { btnSave, btnRef, _lblLink, _lblLastPub, _lblCount, _lblErr });

            _txtLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 9F) };
            tab.Controls.Add(_txtLog); tab.Controls.Add(btns); tab.Controls.Add(gGen); tab.Controls.Add(main);
        }

        private void LoadConfigToUi(AppConfig cfg)
        {
            _chkLanEnabled.Checked = cfg.LanMqtt.Enabled; _chkLanTls.Checked = cfg.LanMqtt.UseTls;
            _txtLanHost.Text = cfg.LanMqtt.Host; _numLanPort.Value = Math.Max(1, Math.Min(65535, cfg.LanMqtt.Port));
            _txtLanUser.Text = cfg.LanMqtt.Username; _txtLanPass.Text = cfg.LanMqtt.Password;
            _chkCloudEnabled.Checked = cfg.CloudMqtt.Enabled; _chkCloudTls.Checked = cfg.CloudMqtt.UseTls;
            _txtCloudHost.Text = cfg.CloudMqtt.Host; _numCloudPort.Value = Math.Max(1, Math.Min(65535, cfg.CloudMqtt.Port));
            _txtCloudUser.Text = cfg.CloudMqtt.Username; _txtCloudPass.Text = cfg.CloudMqtt.Password;
            _txtDeviceName.Text = cfg.DeviceName; _txtBaseTopic.Text = cfg.BaseTopic; _txtPrefix.Text = cfg.DiscoveryPrefix;
            _numInterval.Value = Math.Max(2, Math.Min(300, cfg.IntervalSeconds)); _txtLhmUrl.Text = cfg.LhmUrl;
            _txtNicGuid.Text = cfg.NetworkAdapterGuid; _txtDisks.Text = string.Join(",", cfg.DiskDrives.ToArray());

            bool hasLenovo = HardwareReader.IsLenovoLegionWmiSupported();
            _chkHwSensors.Checked = cfg.EnableHardwareSensors;
            _chkWmi.Checked = hasLenovo && cfg.EnableLenovoWmi;
            _chkEcCtrl.Checked = hasLenovo && cfg.EnableEcModeControl;
            _chkSysSensors.Checked = cfg.EnableSystemSensors;
            _chkNetSpeed.Checked = cfg.EnableNetworkThroughput;
            _chkMediaSync.Checked = cfg.EnableMediaSync;
            _chkRemoteBtns.Checked = cfg.EnableRemoteButtons;
            _chkAutostart.Checked = IsAutostartEnabled();

            _editSensors = new List<SensorDef>(); for (int i = 0; i < cfg.Sensors.Count; i++) _editSensors.Add(cfg.Sensors[i].Clone());
            PopulateSensorGrid();
            _editCommands = new List<CommandDef>(); for (int i = 0; i < cfg.Commands.Count; i++) _editCommands.Add(cfg.Commands[i].Clone());
            PopulateCommandGrid();
        }

        private void PopulateSensorGrid()
        {
            _grid.Rows.Clear();
            for (int i = 0; i < _editSensors.Count; i++)
            {
                SensorDef s = _editSensors[i]; string val = ""; _engine.LiveValues.TryGetValue(s.Id, out val);
                _grid.Rows.Add(s.Enabled, s.Name, s.EntityId, s.Source.ToUpperInvariant(), s.DescribeMatch(), s.Unit, val ?? "-");
            }
        }

        private void PopulateCommandGrid()
        {
            _cmdGrid.Rows.Clear();
            for (int i = 0; i < _editCommands.Count; i++)
            {
                CommandDef c = _editCommands[i];
                string disp = c.ActionType == "sendkeys" && !string.IsNullOrEmpty(c.Param) ? "（已配置）" : (c.Param ?? "");
                _cmdGrid.Rows.Add(c.Enabled, c.Name, c.ActionDisplayName(), disp, c.EntityId);
            }
        }

        private BrokerConfig ReadLanBroker()
        {
            return new BrokerConfig { Enabled = _chkLanEnabled.Checked, UseTls = _chkLanTls.Checked, Host = _txtLanHost.Text.Trim(), Port = (int)_numLanPort.Value, Username = _txtLanUser.Text.Trim(), Password = _txtLanPass.Text };
        }

        private BrokerConfig ReadCloudBroker()
        {
            return new BrokerConfig { Enabled = _chkCloudEnabled.Checked, UseTls = _chkCloudTls.Checked, Host = _txtCloudHost.Text.Trim(), Port = (int)_numCloudPort.Value, Username = _txtCloudUser.Text.Trim(), Password = _txtCloudPass.Text };
        }

        private void SyncCommandGridEdits()
        {
            _cmdGrid.EndEdit();
            for (int i = 0; i < _editCommands.Count && i < _cmdGrid.Rows.Count; i++)
            {
                object ev = _cmdGrid.Rows[i].Cells[0].Value; object nv = _cmdGrid.Rows[i].Cells[1].Value;
                _editCommands[i].Enabled = ev != null && Convert.ToBoolean(ev);
                string nm = nv != null ? Convert.ToString(nv).Trim() : "";
                if (!string.IsNullOrEmpty(nm)) _editCommands[i].Name = nm;
            }
        }

        private void AutoDetectAndFillSensors()
        {
            string url = _txtLhmUrl.Text.Trim();
            string slug = AppConfig.MakeSlug(_txtDeviceName.Text.Trim());
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                List<LhmEntry> entries = HardwareReader.ReadLhmAll(url, out err);
                bool hasLenovo = HardwareReader.IsLenovoLegionWmiSupported();
                List<SensorDef> auto = SensorAutoDetector.BuildAutoDetected(entries, slug, hasLenovo);
                SafeBeginInvoke(delegate
                {
                    if (!string.IsNullOrEmpty(err)) { MessageBox.Show(this, "读取 LHM 失败: " + err, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    if (MessageBox.Show(this, "自动识别到 " + auto.Count + " 个推荐传感器，是否替换当前传感器列表？（原 unique_id 如已迁移请在取消后改用“扫描全部”）",
                        "确认自动识别", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    _editSensors = auto; PopulateSensorGrid(); RefreshLiveGridValues();
                });
            });
        }

        private void ImportLegacyHassAgent()
        {
            AppConfig cfg = _engine.GetConfigSnapshot();
            string summary;
            if (!AgentEngine.ImportFromHassAgentConfig(cfg, out summary))
            {
                MessageBox.Show(this, summary, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); return;
            }
            LoadConfigToUi(cfg);
            MessageBox.Show(this, summary + "\r\n请核对无误后点击“保存并同步到 HA”。", "导入成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void AddCustomCommand()
        {
            SyncCommandGridEdits();
            CommandDef c = new CommandDef { ActionType = "run_app", Icon = "mdi:gesture-tap-button" };
            if (ShowCommandDialog("新增自定义 HA 按钮", c))
            {
                string slug = AppConfig.MakeSlug(_txtDeviceName.Text.Trim());
                string cid = "custom_" + DateTime.UtcNow.Ticks.ToString().Substring(8);
                c.Id = cid; c.UniqueId = "winhabridge_btn_" + slug + "_" + cid; c.EntityId = "button." + slug + "_" + cid;
                _editCommands.Add(c); PopulateCommandGrid();
            }
        }

        private void EditSelectedCommand()
        {
            if (_cmdGrid.CurrentRow == null) return;
            int idx = _cmdGrid.CurrentRow.Index; if (idx < 0 || idx >= _editCommands.Count) return;
            SyncCommandGridEdits(); CommandDef copy = _editCommands[idx].Clone();
            if (ShowCommandDialog("编辑按钮", copy)) { _editCommands[idx] = copy; PopulateCommandGrid(); }
        }

        private void DeleteSelectedCommand()
        {
            if (_cmdGrid.CurrentRow == null) return;
            int idx = _cmdGrid.CurrentRow.Index; if (idx < 0 || idx >= _editCommands.Count) return;
            SyncCommandGridEdits();
            if (MessageBox.Show(this, "确定从列表中删除按钮「" + _editCommands[idx].Name + "」？", "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            { _editCommands.RemoveAt(idx); PopulateCommandGrid(); }
        }

        private void TestSelectedCommand()
        {
            if (_cmdGrid.CurrentRow == null) return;
            int idx = _cmdGrid.CurrentRow.Index; if (idx < 0 || idx >= _editCommands.Count) return;
            SyncCommandGridEdits(); CommandDef c = _editCommands[idx].Clone();
            if (c.IsDangerous() && MessageBox.Show(this, "「" + c.Name + "」会立即让电脑 " + c.ActionDisplayName() + "，确定执行？", "危险操作确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string det; bool ok = CommandExecutor.Execute(c, out det);
                SafeBeginInvoke(delegate { MessageBox.Show(this, (ok ? "执行成功: " : "执行失败: ") + det, "测试结果", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning); });
            });
        }

        private bool ShowCommandDialog(string title, CommandDef target)
        {
            Form dlg = new Form { Text = title, Size = new Size(440, 240), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, Font = Font };
            TextBox tName = new TextBox { Text = target.Name, Left = 104, Top = 19, Width = 295 };
            ComboBox cbAct = new ComboBox { Left = 104, Top = 59, Width = 295, DropDownStyle = ComboBoxStyle.DropDownList };
            int selIdx = 0;
            for (int i = 0; i < CommandDefaults.ActionCatalog.Length; i++)
            {
                cbAct.Items.Add(CommandDefaults.ActionCatalog[i][1]);
                if (string.Equals(CommandDefaults.ActionCatalog[i][0], target.ActionType, StringComparison.OrdinalIgnoreCase)) selIdx = i;
            }
            cbAct.SelectedIndex = selIdx;
            TextBox tParam = new TextBox { Text = target.Param, Left = 104, Top = 99, Width = 295 };
            Button btnOk = new Button { Text = "确定", Left = 226, Top = 158, Width = 80, Height = 28, DialogResult = DialogResult.OK };
            Button btnCancel = new Button { Text = "取消", Left = 319, Top = 158, Width = 80, Height = 28, DialogResult = DialogResult.Cancel };
            dlg.AcceptButton = btnOk; dlg.CancelButton = btnCancel;
            dlg.Controls.AddRange(new Control[] {
                new Label { Text = "按钮名称:", Left = 18, Top = 22, Width = 80 }, tName,
                new Label { Text = "动作类型:", Left = 18, Top = 62, Width = 80 }, cbAct,
                new Label { Text = "参数:", Left = 18, Top = 102, Width = 80 }, tParam,
                new Label { Text = "运行程序填命令或路径；系统内置动作可留空。", Left = 104, Top = 126, Width = 295, ForeColor = Color.Gray },
                btnOk, btnCancel
            });
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            string nm = tName.Text.Trim();
            if (string.IsNullOrEmpty(nm)) { MessageBox.Show(this, "请填写按钮名称。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning); return false; }
            target.Name = nm; target.ActionType = CommandDefaults.ActionCatalog[cbAct.SelectedIndex][0]; target.Param = tParam.Text.Trim();
            return true;
        }

        private void SaveUiToEngine()
        {
            _grid.EndEdit(); SyncCommandGridEdits();
            AppConfig cfg = _engine.GetConfigSnapshot();
            cfg.LanMqtt = ReadLanBroker(); cfg.CloudMqtt = ReadCloudBroker();
            cfg.DeviceName = _txtDeviceName.Text.Trim();
            cfg.DeviceSlug = AppConfig.MakeSlug(cfg.DeviceName);
            cfg.BaseTopic = _txtBaseTopic.Text.Trim().Trim('/');
            cfg.DiscoveryPrefix = _txtPrefix.Text.Trim().Trim('/');
            cfg.IntervalSeconds = (int)_numInterval.Value;
            cfg.LhmUrl = _txtLhmUrl.Text.Trim();
            cfg.NetworkAdapterGuid = string.IsNullOrEmpty(_txtNicGuid.Text.Trim()) ? "auto" : _txtNicGuid.Text.Trim();
            cfg.DiskDrives.Clear();
            string[] parts = _txtDisks.Text.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string dl = parts[i].Trim().Trim(':', '\\').ToUpperInvariant();
                if (dl.Length == 1 && dl[0] >= 'A' && dl[0] <= 'Z' && !cfg.DiskDrives.Contains(dl)) cfg.DiskDrives.Add(dl);
            }
            cfg.EnableHardwareSensors = _chkHwSensors.Checked;
            cfg.EnableLenovoWmi = _chkWmi.Checked; cfg.EnableEcModeControl = _chkEcCtrl.Checked;
            cfg.EnableSystemSensors = _chkSysSensors.Checked; cfg.EnableNetworkThroughput = _chkNetSpeed.Checked;
            cfg.EnableMediaSync = _chkMediaSync.Checked; cfg.EnableRemoteButtons = _chkRemoteBtns.Checked;

            for (int i = 0; i < _editSensors.Count && i < _grid.Rows.Count; i++)
            {
                object ev = _grid.Rows[i].Cells[0].Value; object nv = _grid.Rows[i].Cells[1].Value;
                _editSensors[i].Enabled = ev != null && Convert.ToBoolean(ev);
                string nm = nv != null ? Convert.ToString(nv).Trim() : "";
                if (!string.IsNullOrEmpty(nm)) _editSensors[i].Name = nm;
            }
            cfg.Sensors = new List<SensorDef>(); for (int i = 0; i < _editSensors.Count; i++) cfg.Sensors.Add(_editSensors[i].Clone());
            cfg.Commands = new List<CommandDef>(); for (int i = 0; i < _editCommands.Count; i++) cfg.Commands.Add(_editCommands[i].Clone());
            SetAutostart(_chkAutostart.Checked);
            _engine.SaveConfigAndReconnect(cfg);
            MessageBox.Show(this, "配置已保存，正在重新同步到 Home Assistant。", "已保存", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RefreshLiveGridValues()
        {
            AppConfig cfg = _engine.GetConfigSnapshot();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, string> vals = _engine.SampleHardwareOnce(cfg, null);
                SafeBeginInvoke(delegate
                {
                    for (int i = 0; i < _editSensors.Count && i < _grid.Rows.Count; i++)
                    { string v; _grid.Rows[i].Cells[6].Value = vals.TryGetValue(_editSensors[i].Id, out v) ? v : "-"; }
                });
            });
        }

        private void ScanLhmAndAppend()
        {
            string url = _txtLhmUrl.Text.Trim();
            string slug = AppConfig.MakeSlug(_txtDeviceName.Text.Trim());
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err; List<LhmEntry> entries = HardwareReader.ReadLhmAll(url, out err);
                SafeBeginInvoke(delegate
                {
                    if (!string.IsNullOrEmpty(err)) { MessageBox.Show(this, "读取 LHM 失败: " + err, "扫描失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    HashSet<string> exist = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < _editSensors.Count; i++) if (!string.IsNullOrEmpty(_editSensors[i].SensorId)) exist.Add(_editSensors[i].SensorId);
                    int added = 0;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        LhmEntry e = entries[i];
                        if (!e.NumericValue.HasValue || e.Group == "Timing" || e.Group == "Factors") continue;
                        if (e.SensorId.IndexOf("/nic/", StringComparison.OrdinalIgnoreCase) >= 0 || exist.Contains(e.SensorId)) continue;
                        string sidSlug = Regex.Replace(e.SensorId.ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
                        if (sidSlug.Length > 48) sidSlug = sidSlug.Substring(sidSlug.Length - 48);
                        SensorDef ns = new SensorDef
                        {
                            Enabled = false, Id = "lhm_" + sidSlug, UniqueId = "winhabridge_" + slug + "_" + sidSlug,
                            EntityId = "sensor." + slug + "_" + sidSlug, Name = (e.Hardware.Split(' ')[0]) + " " + e.Name,
                            Source = "lhm", MatchHw = e.Hardware, MatchGroup = e.Group, MatchName = e.Name,
                            SensorId = e.SensorId, Unit = e.Unit, StateClass = "measurement",
                            DeviceClass = e.Group == "Temperatures" ? "temperature" : (e.Group == "Powers" ? "power" : (e.Group == "Clocks" ? "frequency" : "")),
                            Icon = e.Group == "Temperatures" ? "mdi:thermometer" : (e.Group == "Powers" ? "mdi:flash" : (e.Group == "Fans" ? "mdi:fan" : "mdi:gauge")),
                            Decimals = (e.Unit == "MHz" || e.Unit == "RPM" || e.Unit == "MB") ? 0 : 1
                        };
                        _editSensors.Add(ns); exist.Add(e.SensorId); added++;
                    }
                    PopulateSensorGrid(); RefreshLiveGridValues();
                    MessageBox.Show(this, "扫描完成，新增 " + added + " 个可选 LHM 传感器（默认未勾选，需要哪个勾选后保存即可）。", "LHM 扫描", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        private void RefreshStatus()
        {
            _lblLink.Text = "链路: " + _engine.ActiveLink;
            _lblLastPub.Text = "上报: " + _engine.LastPublishText;
            _lblCount.Text = "实体: " + _engine.ActiveSensorCount;
            _lblErr.Text = "错误: " + _engine.ErrorCount;
            AppConfig cfg = _engine.GetConfigSnapshot();
            _lblOvDev.Text = "设备: " + cfg.DeviceName + (HardwareReader.IsLenovoLegionWmiSupported() ? "（Lenovo Legion）" : "（通用 Windows）");
            _lblOvLink.Text = "链路: " + _engine.ActiveLink;
            _lblOvCount.Text = "已同步 HA 实体: " + _engine.ActiveSensorCount + (cfg.EnableMediaSync ? " (+ 媒体同步)" : "");
            _lblOvErr.Text = "错误数: " + _engine.ErrorCount;
            _lblOvNet.Text = "网速: ↓ " + _engine.LastDownKBps.ToString("0.0") + " kB/s  ↑ " + _engine.LastUpKBps.ToString("0.0") + " kB/s" + (string.IsNullOrEmpty(_engine.LastNicName) ? "" : " (" + _engine.LastNicName + ")");
            _lblOvMedia.Text = "媒体: " + _engine.LastMediaSummary + " | 音量 " + _engine.LastVolume + "%" + (_engine.LastMuted ? "（静音）" : "");
            if (HardwareReader.IsLenovoLegionWmiSupported()) _lblOvEc.Text = "EC 性能档位: " + (string.IsNullOrEmpty(_engine.LastEcMode) ? "-" : _engine.LastEcMode);
            _tray.Text = "WinHaBridge: " + (_engine.ActiveLink.Length > 40 ? _engine.ActiveLink.Substring(0, 40) : _engine.ActiveLink);
        }

        private void LoadLogTail()
        {
            try
            {
                if (!File.Exists(_engine.LogPath)) return;
                string[] lines = File.ReadAllLines(_engine.LogPath, Encoding.UTF8);
                int start = Math.Max(0, lines.Length - 120);
                StringBuilder sb = new StringBuilder();
                for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                _txtLog.Text = sb.ToString(); _txtLog.SelectionStart = _txtLog.TextLength; _txtLog.ScrollToCaret();
            }
            catch { }
        }

        private void AppendLogLine(string line) { if (_txtLog.TextLength > 30000) LoadLogTail(); else _txtLog.AppendText(line + Environment.NewLine); }

        private static bool IsAutostartEnabled()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Query /TN WinHaBridge") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                using (Process p = Process.Start(psi)) { p.WaitForExit(3000); return p.ExitCode == 0; }
            }
            catch { return false; }
        }

        private void SetAutostart(bool enable)
        {
            try
            {
                string exe = Application.ExecutablePath;
                string args = enable ? "/Create /TN WinHaBridge /TR \"\\\"" + exe + "\\\" --minimized\" /SC ONLOGON /RL HIGHEST /F" : "/Delete /TN WinHaBridge /F";
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args) { CreateNoWindow = true, UseShellExecute = false };
                using (Process p = Process.Start(psi)) p.WaitForExit(4000);
            }
            catch (Exception ex) { _engine.Log("更新自启计划任务失败: " + ex.Message); }
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            bool minimized = false, headless = false, testOnce = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--minimized") minimized = true;
                else if (args[i] == "--headless") headless = true;
                else if (args[i] == "--test-once") testOnce = true;
            }

            if (testOnce)
            {
                AgentEngine eng = new AgentEngine(baseDir);
                AppConfig cfg = eng.GetConfigSnapshot();
                string lhmErr;
                List<LhmEntry> lhm = HardwareReader.ReadLhmAll(cfg.LhmUrl, out lhmErr);
                Dictionary<string, string> hw = eng.SampleHardwareOnce(cfg, lhm);
                string netSt, nicNm; double downKB, upKB;
                SystemHostBridge.GetNetworkStatusAndSpeed(cfg.NetworkAdapterGuid, out netSt, out downKB, out upKB, out nicNm);
                Dictionary<string, object> outObj = new Dictionary<string, object>();
                outObj["device_name"] = cfg.DeviceName;
                outObj["lenovo_wmi_supported"] = HardwareReader.IsLenovoLegionWmiSupported();
                outObj["lhm_entries"] = lhm.Count;
                outObj["lhm_error"] = lhmErr;
                outObj["cpu_load_pct"] = SystemHostBridge.GetCpuLoadPercent();
                outObj["memory_pct"] = SystemHostBridge.GetMemoryUsagePercent();
                outObj["nic_name"] = nicNm;
                outObj["nic_status"] = netSt;
                outObj["disk_drives"] = cfg.DiskDrives.ToArray();
                outObj["hardware"] = hw;
                Console.WriteLine(JsonHelper.Pretty(JsonHelper.Serializer.Serialize(outObj)));
                return 0;
            }

            if (headless)
            {
                AgentEngine eng = new AgentEngine(baseDir);
                ManualResetEvent quit = new ManualResetEvent(false);
                Console.CancelKeyPress += delegate(object s, ConsoleCancelEventArgs e) { e.Cancel = true; quit.Set(); };
                AppDomain.CurrentDomain.ProcessExit += delegate { quit.Set(); };
                eng.Start();
                quit.WaitOne();
                eng.Stop();
                return 0;
            }

            string showFlag = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinHaBridge.show");
            Process cur = Process.GetCurrentProcess();
            Process[] others = Process.GetProcessesByName(cur.ProcessName);
            for (int i = 0; i < others.Length; i++)
            {
                try
                {
                    if (others[i].Id != cur.Id && others[i].SessionId == cur.SessionId)
                    {
                        if (!minimized) { try { File.WriteAllText(showFlag, DateTime.UtcNow.Ticks.ToString(), new UTF8Encoding(false)); } catch { } }
                        return 0;
                    }
                }
                catch { }
            }
            try { if (File.Exists(showFlag)) File.Delete(showFlag); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AgentEngine engine = new AgentEngine(baseDir);
            MainForm form = new MainForm(engine, minimized, showFlag);
            engine.Start();
            Application.Run(form);
            engine.Stop();
            return 0;
        }
    }
}
