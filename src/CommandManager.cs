using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace WinHaBridge
{
    internal sealed class CommandDef
    {
        public bool Enabled;
        public string Id;
        public string UniqueId;
        public string EntityId;
        public string Name;
        public string ActionType;
        public string Param;
        public string Icon;

        public CommandDef()
        {
            Enabled = true;
            Id = "";
            UniqueId = "";
            EntityId = "";
            Name = "";
            ActionType = "run_app";
            Param = "";
            Icon = "mdi:gesture-tap-button";
        }

        public CommandDef Clone()
        {
            CommandDef c = new CommandDef();
            c.Enabled = Enabled;
            c.Id = Id;
            c.UniqueId = UniqueId;
            c.EntityId = EntityId;
            c.Name = Name;
            c.ActionType = ActionType;
            c.Param = Param;
            c.Icon = Icon;
            return c;
        }

        public string ActionDisplayName()
        {
            return CommandDefaults.ActionTypeLabel(ActionType);
        }

        public bool IsDangerous()
        {
            return ActionType == "shutdown" || ActionType == "restart" ||
                   ActionType == "hibernate" || ActionType == "winformssleep" ||
                   ActionType == "sleep";
        }
    }

    internal static class CommandDefaults
    {
        public static readonly string[][] ActionCatalog = new string[][]
        {
            new string[] { "lock", "锁屏" },
            new string[] { "mediamute", "静音切换" },
            new string[] { "monitorsleep", "关闭显示器" },
            new string[] { "monitorwake", "唤醒显示器" },
            new string[] { "winformssleep", "系统睡眠" },
            new string[] { "sleep", "睡眠（备选）" },
            new string[] { "hibernate", "系统休眠" },
            new string[] { "restart", "重启电脑" },
            new string[] { "shutdown", "关闭电脑" },
            new string[] { "sendkeys", "模拟键盘输入" },
            new string[] { "run_app", "运行程序或命令" }
        };

        public static string ActionTypeLabel(string actionType)
        {
            for (int i = 0; i < ActionCatalog.Length; i++)
            {
                if (string.Equals(ActionCatalog[i][0], actionType, StringComparison.OrdinalIgnoreCase))
                    return ActionCatalog[i][1];
            }
            return actionType ?? "";
        }

        public static List<CommandDef> BuildUniversalDefaults(string deviceSlug)
        {
            string slug = string.IsNullOrEmpty(deviceSlug) ? "win" : deviceSlug;
            List<CommandDef> list = new List<CommandDef>();
            list.Add(Make(slug, "lock", "锁屏", "lock", "", "mdi:lock-outline"));
            list.Add(Make(slug, "mediamute", "静音切换", "mediamute", "", "mdi:volume-off"));
            list.Add(Make(slug, "monitorsleep", "关闭显示器", "monitorsleep", "", "mdi:monitor-off"));
            list.Add(Make(slug, "monitorwake", "唤醒显示器", "monitorwake", "", "mdi:monitor"));
            list.Add(Make(slug, "sleep", "系统睡眠", "sleep", "", "mdi:power-sleep"));
            list.Add(Make(slug, "hibernate", "系统休眠", "hibernate", "", "mdi:power-sleep"));
            list.Add(Make(slug, "restart", "重启电脑", "restart", "", "mdi:restart"));
            list.Add(Make(slug, "shutdown", "关闭电脑", "shutdown", "", "mdi:power"));
            return list;
        }

        public static List<CommandDef> ImportFromHassAgent(string hassCommandsJsonPath, string deviceSlug)
        {
            List<CommandDef> list = new List<CommandDef>();
            if (string.IsNullOrEmpty(hassCommandsJsonPath) || !File.Exists(hassCommandsJsonPath)) return list;
            try
            {
                object parsed = JsonHelper.Serializer.DeserializeObject(File.ReadAllText(hassCommandsJsonPath, Encoding.UTF8));
                object[] arr = parsed as object[];
                if (arr == null) return list;
                string slug = string.IsNullOrEmpty(deviceSlug) ? "win" : deviceSlug;

                for (int i = 0; i < arr.Length; i++)
                {
                    Dictionary<string, object> d = arr[i] as Dictionary<string, object>;
                    if (d == null) continue;
                    string uid = DictStr(d, "Id");
                    string rawName = DictStr(d, "EntityName");
                    if (string.IsNullOrEmpty(rawName)) rawName = DictStr(d, "Name");
                    string type = DictStr(d, "Type");
                    string cmdStr = DictStr(d, "Command");
                    if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(rawName)) continue;

                    string id = Regex.Replace(rawName.ToLowerInvariant(), @"[^a-z0-9_]+", "_").Trim('_');
                    if (string.IsNullOrEmpty(id)) id = "btn_" + i;

                    string act = "run_app";
                    string param = cmdStr;
                    string icon = "mdi:gesture-tap-button";
                    string label = rawName;
                    switch (type)
                    {
                        case "LockCommand": act = "lock"; param = ""; icon = "mdi:lock-outline"; label = "锁屏"; break;
                        case "MediaMuteCommand": act = "mediamute"; param = ""; icon = "mdi:volume-off"; label = "静音切换"; break;
                        case "MonitorSleepCommand": act = "monitorsleep"; param = ""; icon = "mdi:monitor-off"; label = "关闭显示器"; break;
                        case "MonitorWakeCommand": act = "monitorwake"; param = ""; icon = "mdi:monitor"; label = "唤醒显示器"; break;
                        case "WinformsSleepCommand": act = "winformssleep"; param = ""; icon = "mdi:power-sleep"; label = "系统睡眠"; break;
                        case "SleepCommand": act = "sleep"; param = ""; icon = "mdi:power-sleep"; label = "睡眠（备选）"; break;
                        case "HibernateCommand": act = "hibernate"; param = ""; icon = "mdi:power-sleep"; label = "系统休眠"; break;
                        case "RestartCommand": act = "restart"; param = ""; icon = "mdi:restart"; label = "重启电脑"; break;
                        case "ShutdownCommand": act = "shutdown"; param = ""; icon = "mdi:power"; label = "关闭电脑"; break;
                        case "MultipleKeysCommand":
                            act = "sendkeys";
                            icon = "mdi:key-variant";
                            param = "";
                            object keysObj;
                            if (d.TryGetValue("Keys", out keysObj) && keysObj is IEnumerable && !(keysObj is string))
                            {
                                foreach (object k in (IEnumerable)keysObj)
                                {
                                    string ks = Convert.ToString(k);
                                    if (!string.IsNullOrEmpty(ks)) { param = ks; break; }
                                }
                            }
                            if (id == "unlockkeys") label = "解锁键鼠";
                            break;
                    }

                    CommandDef c = new CommandDef();
                    c.Enabled = true;
                    c.Id = id;
                    c.UniqueId = uid;
                    c.EntityId = "button." + slug + "_" + id;
                    c.Name = label;
                    c.ActionType = act;
                    c.Param = param ?? "";
                    c.Icon = icon;
                    list.Add(c);
                }
            }
            catch { }
            return list;
        }

        private static string DictStr(Dictionary<string, object> d, string k)
        {
            object o;
            if (d != null && d.TryGetValue(k, out o) && o != null) return Convert.ToString(o).Trim();
            return "";
        }

        private static CommandDef Make(string slug, string id, string name, string actionType, string param, string icon)
        {
            CommandDef c = new CommandDef();
            c.Enabled = true;
            c.Id = id;
            c.UniqueId = "winhabridge_btn_" + slug + "_" + id;
            c.EntityId = "button." + slug + "_" + id;
            c.Name = name;
            c.ActionType = actionType;
            c.Param = param ?? "";
            c.Icon = icon;
            return c;
        }
    }

    internal static class CommandExecutor
    {
        [DllImport("user32.dll")]
        private static extern bool LockWorkStation();

        [DllImport("user32.dll")]
        private static extern IntPtr PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        private const uint WM_SYSCOMMAND = 0x0112;
        private const int SC_MONITORPOWER = 0xF170;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const byte VK_UP = 0x26;

        public static bool Execute(CommandDef cmd, out string detail)
        {
            detail = "";
            if (cmd == null) { detail = "指令为空"; return false; }
            try
            {
                string t = (cmd.ActionType ?? "").Trim().ToLowerInvariant();
                if (t == "lock") { LockWorkStation(); detail = "已锁屏"; return true; }
                if (t == "mediamute") { SystemHostBridge.ToggleAudioMute(); detail = "已切换静音"; return true; }
                if (t == "monitorsleep") { PostMessage(new IntPtr(0xFFFF), WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(2)); detail = "已关闭显示器"; return true; }
                if (t == "monitorwake")
                {
                    PostMessage(new IntPtr(0xFFFF), WM_SYSCOMMAND, new IntPtr(SC_MONITORPOWER), new IntPtr(-1));
                    mouse_event(MOUSEEVENTF_MOVE, 1, 0, 0, UIntPtr.Zero);
                    SystemHostBridge.TapVirtualKey(VK_UP);
                    detail = "已发送唤醒显示器信号";
                    return true;
                }
                if (t == "winformssleep" || t == "sleep")
                {
                    Application.SetSuspendState(PowerState.Suspend, false, false);
                    detail = "已触发系统睡眠";
                    return true;
                }
                if (t == "hibernate")
                {
                    ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", "/h");
                    psi.CreateNoWindow = true; psi.UseShellExecute = false;
                    Process.Start(psi);
                    detail = "已触发系统休眠";
                    return true;
                }
                if (t == "restart")
                {
                    ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", "/r /t 0");
                    psi.CreateNoWindow = true; psi.UseShellExecute = false;
                    Process.Start(psi);
                    detail = "已触发重启";
                    return true;
                }
                if (t == "shutdown")
                {
                    ProcessStartInfo psi = new ProcessStartInfo("shutdown.exe", "/s /t 0");
                    psi.CreateNoWindow = true; psi.UseShellExecute = false;
                    Process.Start(psi);
                    detail = "已触发关机";
                    return true;
                }
                if (t == "sendkeys")
                {
                    if (string.IsNullOrEmpty(cmd.Param)) { detail = "未配置输入内容"; return false; }
                    SendKeys.SendWait(cmd.Param);
                    detail = "已发送键盘输入";
                    return true;
                }
                if (t == "run_app")
                {
                    if (string.IsNullOrEmpty(cmd.Param)) { detail = "未配置程序路径或命令"; return false; }
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c " + cmd.Param);
                    psi.CreateNoWindow = true; psi.UseShellExecute = false;
                    Process.Start(psi);
                    detail = "已执行命令";
                    return true;
                }
                detail = "不支持的动作类型: " + cmd.ActionType;
                return false;
            }
            catch (Exception ex)
            {
                detail = ex.Message;
                return false;
            }
        }
    }
}
