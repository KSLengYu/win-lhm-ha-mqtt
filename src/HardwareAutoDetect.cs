using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace WinHaBridge
{
    internal sealed class LhmEntry
    {
        public string Hardware;
        public string HardwareType; // "cpu", "gpu", "nvme", "hdd", "ram", "battery", "mainboard", "other"
        public string Group;
        public string Name;
        public string SensorId;
        public string RawValue;
        public double? NumericValue;
        public string Unit;
    }

    internal static class HardwareReader
    {
        private static readonly Regex NumRegex = new Regex(@"-?\d+(\.\d+)?", RegexOptions.Compiled);
        private static bool _lenovoChecked;
        private static bool _lenovoSupported;

        public static bool IsLenovoLegionWmiSupported()
        {
            if (_lenovoChecked) return _lenovoSupported;
            _lenovoChecked = true;
            _lenovoSupported = false;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_OTHER_METHOD"))
                using (ManagementObjectCollection col = s.Get())
                {
                    if (col.Count > 0) _lenovoSupported = true;
                }
            }
            catch { }
            if (!_lenovoSupported)
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_GAMEZONE_DATA"))
                    using (ManagementObjectCollection col = s.Get())
                    {
                        if (col.Count > 0) _lenovoSupported = true;
                    }
                }
                catch { }
            }
            return _lenovoSupported;
        }

        public static List<LhmEntry> ReadLhmAll(string url, out string err)
        {
            err = "";
            List<LhmEntry> entries = new List<LhmEntry>();
            if (string.IsNullOrEmpty(url))
            {
                err = "LHM URL 为空";
                return entries;
            }
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Proxy = null;
                req.Timeout = 3000;
                req.ReadWriteTimeout = 3000;
                req.KeepAlive = false;
                string raw;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    raw = sr.ReadToEnd();
                }
                object obj = JsonHelper.Serializer.DeserializeObject(raw);
                // LHM JSON structure: depth 0 = "Sensor", depth 1 = Computer, depth 2 = Hardware, depth 3 = Group, depth 4 = Sensor leaf
                WalkLhm(obj, 0, "", "", entries);
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }
            return entries;
        }

        private static void WalkLhm(object node, int depth, string hw, string grp, List<LhmEntry> outList)
        {
            Dictionary<string, object> dict = node as Dictionary<string, object>;
            if (dict == null) return;

            string text = DictStr(dict, "Text");
            string sid = DictStr(dict, "SensorId");
            string val = DictStr(dict, "Value");

            string nextHw = hw;
            string nextGrp = grp;

            if (string.IsNullOrEmpty(sid))
            {
                if (IsGroupName(text))
                {
                    nextGrp = text;
                }
                else if (depth == 2 && !string.IsNullOrEmpty(text))
                {
                    nextHw = text;
                    nextGrp = "";
                }
                else if (depth >= 3 && !string.IsNullOrEmpty(text) && !IsGroupName(text))
                {
                    // Sub-hardware (e.g., SuperIO chip under mainboard)
                    if (string.IsNullOrEmpty(grp))
                    {
                        nextHw = text;
                    }
                }
            }
            else if (!string.IsNullOrEmpty(val))
            {
                LhmEntry e = new LhmEntry();
                e.Hardware = hw;
                e.Group = grp;
                e.Name = text;
                e.SensorId = sid;
                e.RawValue = val;
                e.HardwareType = ClassifyHardware(sid, hw);
                Match m = NumRegex.Match(val.Replace(',', '.'));
                double parsed;
                if (m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    e.NumericValue = parsed;
                    int idx = m.Index + m.Length;
                    e.Unit = idx < val.Length ? val.Substring(idx).Trim() : "";
                }
                outList.Add(e);
            }

            object childrenObj;
            if (dict.TryGetValue("Children", out childrenObj))
            {
                IEnumerable list = childrenObj as IEnumerable;
                if (list != null && !(childrenObj is string))
                {
                    foreach (object child in list)
                    {
                        WalkLhm(child, depth + 1, nextHw, nextGrp, outList);
                    }
                }
            }
        }

        private static string ClassifyHardware(string sid, string hw)
        {
            string s = (sid ?? "").ToLowerInvariant();
            string h = (hw ?? "").ToLowerInvariant();
            if (s.StartsWith("/intelcpu/") || s.StartsWith("/amdcpu/")) return "cpu";
            if (s.StartsWith("/gpu-")) return "gpu";
            if (s.StartsWith("/nvme/")) return "nvme";
            if (s.StartsWith("/hdd/")) return "hdd";
            if (s.StartsWith("/memory/") || s.StartsWith("/ram/")) return "ram";
            if (s.StartsWith("/battery/")) return "battery";
            if (s.StartsWith("/lpc/") || s.StartsWith("/mainboard/") || s.StartsWith("/superio/")) return "mainboard";
            if (h.Contains("nvidia") || h.Contains("radeon") || h.Contains("geforce") || h.Contains("graphics")) return "gpu";
            return "other";
        }

        private static bool IsGroupName(string t)
        {
            return t == "Voltages" || t == "Powers" || t == "Clocks" || t == "Temperatures" ||
                   t == "Load" || t == "Fans" || t == "Controls" || t == "Levels" ||
                   t == "Data" || t == "Small Data" || t == "Throughput" || t == "Factors" ||
                   t == "Currents" || t == "Energies" || t == "Timing";
        }

        private static string DictStr(Dictionary<string, object> d, string key)
        {
            object o;
            if (d.TryGetValue(key, out o) && o != null) return Convert.ToString(o);
            return "";
        }

        public static double? MatchLhmValue(SensorDef s, List<LhmEntry> entries)
        {
            if (entries == null || entries.Count == 0) return null;

            if (!string.IsNullOrEmpty(s.SensorId))
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    if (string.Equals(entries[i].SensorId, s.SensorId, StringComparison.OrdinalIgnoreCase) && entries[i].NumericValue.HasValue)
                    {
                        return entries[i].NumericValue.Value;
                    }
                }
            }

            double? v = FindByRule(entries, s.MatchHw, s.MatchGroup, s.MatchName);
            if (v.HasValue) return v;

            if (!string.IsNullOrEmpty(s.FallbackName))
            {
                return FindByRule(entries, s.MatchHw, s.MatchGroup, s.FallbackName);
            }
            return null;
        }

        private static double? FindByRule(List<LhmEntry> entries, string hwRule, string grpRule, string nameRule)
        {
            string[] hwParts = (hwRule ?? "").Split(new char[] { '&' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < entries.Count; i++)
            {
                LhmEntry e = entries[i];
                if (!e.NumericValue.HasValue) continue;
                bool hwOk = true;
                for (int j = 0; j < hwParts.Length; j++)
                {
                    string part = hwParts[j].Trim();
                    if (part.Length > 0 && (e.Hardware ?? "").IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        hwOk = false;
                        break;
                    }
                }
                if (!hwOk) continue;
                if (!string.IsNullOrEmpty(grpRule) && !string.Equals(e.Group, grpRule, StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(nameRule) && !string.Equals(e.Name, nameRule, StringComparison.OrdinalIgnoreCase)) continue;
                return e.NumericValue.Value;
            }
            return null;
        }

        public static Dictionary<string, object> ReadLenovoWmi(out string err)
        {
            err = "";
            Dictionary<string, object> res = new Dictionary<string, object>();
            if (!IsLenovoLegionWmiSupported()) return res;

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_OTHER_METHOD"))
                using (ManagementObjectCollection col = searcher.Get())
                {
                    foreach (ManagementObject obj in col)
                    {
                        using (obj)
                        {
                            int? f1 = CallFeatureGet(obj, 0x04030001u);
                            int? f2 = CallFeatureGet(obj, 0x04030002u);
                            if (f1.HasValue && f1.Value >= 0 && f1.Value <= 15000) res["fan1_rpm"] = (double)f1.Value;
                            if (f2.HasValue && f2.Value >= 0 && f2.Value <= 15000) res["fan2_rpm"] = (double)f2.Value;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                err = "WMI Fan: " + ex.Message;
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_GAMEZONE_DATA"))
                using (ManagementObjectCollection col = searcher.Get())
                {
                    foreach (ManagementObject obj in col)
                    {
                        using (obj)
                        {
                            ManagementBaseObject outParams = obj.InvokeMethod("GetSmartFanMode", null, null);
                            if (outParams != null)
                            {
                                object d = GetPropIgnoreCase(outParams, "Data");
                                if (d != null)
                                {
                                    res["ec_mode_raw"] = Convert.ToInt32(d);
                                }
                            }
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                err = (err.Length > 0 ? err + "; " : "") + "WMI Mode: " + ex.Message;
            }
            return res;
        }

        public static bool SetLenovoEcMode(uint modeCode, out string err)
        {
            err = "";
            if (!IsLenovoLegionWmiSupported())
            {
                err = "当前主板不支持联想拯救者 WMI";
                return false;
            }
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_GAMEZONE_DATA"))
                using (ManagementObjectCollection col = searcher.Get())
                {
                    foreach (ManagementObject obj in col)
                    {
                        using (obj)
                        {
                            ManagementBaseObject inParams = obj.GetMethodParameters("SetSmartFanMode");
                            inParams["Data"] = modeCode;
                            obj.InvokeMethod("SetSmartFanMode", inParams, null);
                            return true;
                        }
                    }
                }
                err = "LENOVO_GAMEZONE_DATA instance not found";
                return false;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        private static int? CallFeatureGet(ManagementObject obj, uint id)
        {
            try
            {
                ManagementBaseObject inParams = obj.GetMethodParameters("GetFeatureValue");
                inParams["IDs"] = id;
                ManagementBaseObject outParams = obj.InvokeMethod("GetFeatureValue", inParams, null);
                if (outParams != null)
                {
                    object v = GetPropIgnoreCase(outParams, "value");
                    if (v != null) return Convert.ToInt32(v);
                }
            }
            catch { }
            return null;
        }

        private static object GetPropIgnoreCase(ManagementBaseObject obj, string name)
        {
            foreach (PropertyData pd in obj.Properties)
            {
                if (string.Equals(pd.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return pd.Value;
                }
            }
            return null;
        }

        public static string EcModeCodeToName(int code)
        {
            switch (code)
            {
                case 1: return "安静";
                case 2: return "均衡";
                case 3: return "狂暴";
                case 224: return "超能";
                case 255: return "自定义";
                default: return "";
            }
        }

        public static uint? EcModeNameToCode(string name)
        {
            string n = (name ?? "").Trim();
            if (n == "安静") return 1u;
            if (n == "均衡") return 2u;
            if (n == "狂暴") return 3u;
            if (n == "超能") return 224u;
            if (n == "自定义") return 255u;
            return null;
        }
    }

    internal static class SensorAutoDetector
    {
        public static List<SensorDef> BuildAutoDetected(List<LhmEntry> entries, string deviceSlug, bool lenovoWmiSupported)
        {
            List<SensorDef> list = new List<SensorDef>();
            HashSet<string> usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string slug = string.IsNullOrEmpty(deviceSlug) ? "win" : deviceSlug;

            if (entries != null && entries.Count > 0)
            {
                // 1. CPU Temperature & Power
                LhmEntry cpuTemp = FindFirst(entries, "cpu", "Temperatures", new string[] { "CPU Package", "Tctl/Tdie", "Core Max", "Core (Tctl/Tdie)" });
                if (cpuTemp != null) AddLhm(list, usedIds, slug, "cpu_temp", "CPU 温度", cpuTemp, "°C", "temperature", "mdi:thermometer", 1, "Core Max");

                LhmEntry cpuPow = FindFirst(entries, "cpu", "Powers", new string[] { "CPU Package", "Package" });
                if (cpuPow != null) AddLhm(list, usedIds, slug, "cpu_power", "CPU 封装功耗", cpuPow, "W", "power", "mdi:flash", 1, "");

                // 2. GPUs (supports single or dual GPU, NVIDIA/AMD/Intel)
                List<string> gpuNames = new List<string>();
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].HardwareType == "gpu" && !string.IsNullOrEmpty(entries[i].Hardware) && !gpuNames.Contains(entries[i].Hardware))
                    {
                        gpuNames.Add(entries[i].Hardware);
                    }
                }
                for (int g = 0; g < gpuNames.Count; g++)
                {
                    string gName = gpuNames[g];
                    string gTag = gpuNames.Count == 1 ? "gpu" : ("gpu" + g);
                    string shortName = ShortGpuName(gName);
                    List<LhmEntry> gEntries = FilterByHw(entries, gName);

                    LhmEntry gLoad = FindFirst(gEntries, "gpu", "Load", new string[] { "GPU Core", "D3D 3D" });
                    if (gLoad != null) AddLhm(list, usedIds, slug, gTag + "_load", shortName + " 负载", gLoad, "%", "", "mdi:expansion-card", 1, "D3D 3D");

                    LhmEntry gTemp = FindFirst(gEntries, "gpu", "Temperatures", new string[] { "GPU Core" });
                    if (gTemp != null) AddLhm(list, usedIds, slug, gTag + "_temp", shortName + " 温度", gTemp, "°C", "temperature", "mdi:thermometer", 1, "");

                    LhmEntry gPow = FindFirst(gEntries, "gpu", "Powers", new string[] { "GPU Package", "GPU Power" });
                    if (gPow != null) AddLhm(list, usedIds, slug, gTag + "_power", shortName + " 功耗", gPow, "W", "power", "mdi:flash", 1, "");

                    LhmEntry gVramT = FindFirst(gEntries, "gpu", "Temperatures", new string[] { "GPU Memory Junction", "GPU Hot Spot" });
                    if (gVramT != null) AddLhm(list, usedIds, slug, gTag + "_vram_temp", shortName + " 显存温度", gVramT, "°C", "temperature", "mdi:thermometer-lines", 1, "");

                    LhmEntry gVramU = FindFirst(gEntries, "gpu", "Data", new string[] { "GPU Memory Used" });
                    if (gVramU == null) gVramU = FindFirst(gEntries, "gpu", "Small Data", new string[] { "GPU Memory Used" });
                    if (gVramU != null) AddLhm(list, usedIds, slug, gTag + "_vram_used", shortName + " 显存已用", gVramU, string.IsNullOrEmpty(gVramU.Unit) ? "MB" : gVramU.Unit, "data_size", "mdi:memory", 0, "");

                    LhmEntry gClk = FindFirst(gEntries, "gpu", "Clocks", new string[] { "GPU Core" });
                    if (gClk != null) AddLhm(list, usedIds, slug, gTag + "_clock", shortName + " 核心频率", gClk, "MHz", "frequency", "mdi:sine-wave", 0, "");
                }

                // 3. Storage drive temperatures (NVMe & HDD/SSD)
                int dIdx = 0;
                HashSet<string> seenDrives = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < entries.Count; i++)
                {
                    LhmEntry e = entries[i];
                    if ((e.HardwareType == "nvme" || e.HardwareType == "hdd") &&
                        string.Equals(e.Group, "Temperatures", StringComparison.OrdinalIgnoreCase) &&
                        e.NumericValue.HasValue && !seenDrives.Contains(e.Hardware))
                    {
                        if (string.Equals(e.Name, "Composite Temperature", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(e.Name, "Temperature", StringComparison.OrdinalIgnoreCase) ||
                            e.Name.IndexOf("Temperature", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            seenDrives.Add(e.Hardware);
                            string label = e.Hardware.Length > 18 ? e.Hardware.Substring(0, 18).Trim() : e.Hardware;
                            AddLhm(list, usedIds, slug, "disk" + dIdx + "_temp", label + " 温度", e, "°C", "temperature", "mdi:harddisk", 0, "Temperature");
                            dIdx++;
                        }
                    }
                }

                // 4. Memory DIMM temperature (first non-zero DIMM)
                for (int i = 0; i < entries.Count; i++)
                {
                    LhmEntry e = entries[i];
                    if (e.HardwareType == "ram" && string.Equals(e.Group, "Temperatures", StringComparison.OrdinalIgnoreCase) &&
                        e.NumericValue.HasValue && e.NumericValue.Value > 5)
                    {
                        AddLhm(list, usedIds, slug, "dimm_temp", "内存温度", e, "°C", "temperature", "mdi:memory", 1, "");
                        break;
                    }
                }

                // 5. Battery Charge/Discharge Power
                LhmEntry battPow = FindFirst(entries, "battery", "Powers", new string[] { "Charge/Discharge Rate" });
                if (battPow != null) AddLhm(list, usedIds, slug, "battery_power", "电池功率", battPow, "W", "power", "mdi:battery-charging", 1, "");

                // 6. Motherboard Fans (when Lenovo WMI is not active)
                if (!lenovoWmiSupported)
                {
                    int fIdx = 1;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        LhmEntry e = entries[i];
                        if (e.HardwareType == "mainboard" && string.Equals(e.Group, "Fans", StringComparison.OrdinalIgnoreCase) &&
                            e.NumericValue.HasValue && e.NumericValue.Value > 0 && fIdx <= 4)
                        {
                            AddLhm(list, usedIds, slug, "fan" + fIdx + "_rpm", "风扇 " + fIdx + " (" + e.Name + ")", e, "RPM", "", "mdi:fan", 0, "");
                            fIdx++;
                        }
                    }
                }
            }

            // Lenovo Legion dual fans via WMI
            if (lenovoWmiSupported)
            {
                list.Add(MakeWmi(slug, "fan1_rpm", "CPU 风扇转速", "fan1_rpm"));
                list.Add(MakeWmi(slug, "fan2_rpm", "GPU 风扇转速", "fan2_rpm"));
            }

            return list;
        }

        private static List<LhmEntry> FilterByHw(List<LhmEntry> entries, string hw)
        {
            List<LhmEntry> res = new List<LhmEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                if (string.Equals(entries[i].Hardware, hw, StringComparison.OrdinalIgnoreCase)) res.Add(entries[i]);
            }
            return res;
        }

        private static LhmEntry FindFirst(List<LhmEntry> entries, string hwType, string grp, string[] names)
        {
            for (int n = 0; n < names.Length; n++)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    LhmEntry e = entries[i];
                    if (e.HardwareType == hwType &&
                        string.Equals(e.Group, grp, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(e.Name, names[n], StringComparison.OrdinalIgnoreCase) &&
                        e.NumericValue.HasValue)
                    {
                        return e;
                    }
                }
            }
            return null;
        }

        private static string ShortGpuName(string hw)
        {
            if (hw.IndexOf("RTX ", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Match m = Regex.Match(hw, @"RTX\s*\d+\w*", RegexOptions.IgnoreCase);
                if (m.Success) return m.Value.ToUpperInvariant();
            }
            if (hw.IndexOf("GTX ", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Match m = Regex.Match(hw, @"GTX\s*\d+\w*", RegexOptions.IgnoreCase);
                if (m.Success) return m.Value.ToUpperInvariant();
            }
            if (hw.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0) return "Intel 核显";
            if (hw.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || hw.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) return "AMD 显卡";
            return hw.Length > 14 ? hw.Substring(0, 14).Trim() : hw;
        }

        private static void AddLhm(List<SensorDef> list, HashSet<string> usedIds, string slug, string id, string name,
            LhmEntry e, string unit, string dcls, string icon, int dec, string fallback)
        {
            if (!usedIds.Add(id)) return;
            SensorDef s = new SensorDef();
            s.Enabled = true;
            s.Id = id;
            s.UniqueId = "winhabridge_" + slug + "_" + id;
            s.EntityId = "sensor." + slug + "_" + id;
            s.Name = name;
            s.Source = "lhm";
            s.MatchHw = e.Hardware;
            s.MatchGroup = e.Group;
            s.MatchName = e.Name;
            s.FallbackName = fallback;
            s.SensorId = e.SensorId;
            s.Unit = unit;
            s.DeviceClass = dcls;
            s.StateClass = "measurement";
            s.Icon = icon;
            s.Decimals = dec;
            list.Add(s);
        }

        private static SensorDef MakeWmi(string slug, string id, string name, string wmiKey)
        {
            SensorDef s = new SensorDef();
            s.Enabled = true;
            s.Id = id;
            s.UniqueId = "winhabridge_" + slug + "_" + id;
            s.EntityId = "sensor." + slug + "_" + id;
            s.Name = name;
            s.Source = "wmi";
            s.MatchHw = "Lenovo WMI";
            s.MatchGroup = "WMI";
            s.MatchName = wmiKey;
            s.Unit = "RPM";
            s.DeviceClass = "";
            s.StateClass = "measurement";
            s.Icon = "mdi:fan";
            s.Decimals = 0;
            return s;
        }
    }
}
