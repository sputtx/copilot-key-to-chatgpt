// CopilotToChatGPT — Remap the Windows 11 Copilot key (Win+Shift+F23) to toggle the OpenAI ChatGPT desktop app.
// Automatically detects OpenAI's Microsoft Store / MSIX package via AppxManifest.xml (handles both OpenAI.ChatGPT-Desktop_* and OpenAI.Codex_*).
// Compiles natively with Windows' built-in .NET Framework csc.exe (zero external dependencies).
// License: MIT

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;

namespace CopilotToChatGPT
{
    static class Program
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int VK_F23 = 0x86;
        private const int WM_TOGGLE_APP = 0x8001;
        private const int WM_REHOOK = 0x8002;
        private const uint WM_CLOSE = 0x0010;

        private const int SW_SHOWMAXIMIZED = 3;
        private const int SW_MINIMIZE = 6;
        private const int SW_RESTORE = 9;
        private const uint WPF_RESTORETOMAXIMIZED = 0x0002;
        private const uint GA_ROOTOWNER = 3;
        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WS_MAXIMIZEBOX = 0x00010000;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private static IntPtr _hookId = IntPtr.Zero;
        private static LowLevelKeyboardProc _hookProc;
        private static MessageWindow _msgWindow;
        private static bool _f23Down = false;
        private static int _lastTriggerTick = 0;
        private static int _toggleInFlight = 0;
        private static bool _closeToTray = false;
        private static string _customAumid = null;

        private const string DefaultChatGptAumid = @"OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0!App";

        [STAThread]
        static void Main(string[] args)
        {
            bool oneShotToggle = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--toggle", StringComparison.OrdinalIgnoreCase))
                {
                    oneShotToggle = true;
                }
                else if (string.Equals(args[i], "--close-to-tray", StringComparison.OrdinalIgnoreCase))
                {
                    _closeToTray = true;
                }
                else if (string.Equals(args[i], "--aumid", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _customAumid = args[++i];
                }
            }

            if (oneShotToggle)
            {
                ToggleChatGPT();
                return;
            }

            bool createdNew;
            using (var mutex = new Mutex(true, @"Local\CopilotToChatGPT_SingleInstance_Mutex", out createdNew))
            {
                if (!createdNew)
                {
                    return;
                }

                _msgWindow = new MessageWindow();
                _hookProc = HookCallback;
                InstallHook();
                SystemEvents.PowerModeChanged += OnPowerModeChanged;

                try
                {
                    Application.Run();
                }
                finally
                {
                    SystemEvents.PowerModeChanged -= OnPowerModeChanged;
                    if (_hookId != IntPtr.Zero)
                    {
                        UnhookWindowsHookEx(_hookId);
                    }
                    _msgWindow.DestroyHandle();
                }
            }
        }

        private static void InstallHook()
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _hookProc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private static void ReinstallHook()
        {
            try
            {
                if (_hookId != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookId);
                    _hookId = IntPtr.Zero;
                }
                _f23Down = false;
                Interlocked.Exchange(ref _toggleInFlight, 0);
                InstallHook();
            }
            catch { }
        }

        private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume && _msgWindow != null && _msgWindow.Handle != IntPtr.Zero)
            {
                PostMessage(_msgWindow.Handle, WM_REHOOK, IntPtr.Zero, IntPtr.Zero);
            }
        }

        private class MessageWindow : NativeWindow
        {
            public MessageWindow()
            {
                CreateHandle(new CreateParams());
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_TOGGLE_APP)
                {
                    if (Interlocked.CompareExchange(ref _toggleInFlight, 1, 0) == 0)
                    {
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                Thread.Sleep(30);
                                ToggleChatGPT();
                            }
                            finally
                            {
                                Interlocked.Exchange(ref _toggleInFlight, 0);
                            }
                        });
                    }
                    return;
                }
                if (m.Msg == WM_REHOOK)
                {
                    ReinstallHook();
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                KBDLLHOOKSTRUCT kbd = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if (kbd.vkCode == VK_F23)
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                    {
                        int now = Environment.TickCount;
                        int elapsed = unchecked(now - _lastTriggerTick);
                        if (_f23Down && elapsed > 800) _f23Down = false;
                        if (!_f23Down && elapsed > 280)
                        {
                            _f23Down = true;
                            _lastTriggerTick = now;
                            PostMessage(_msgWindow.Handle, WM_TOGGLE_APP, IntPtr.Zero, IntPtr.Zero);
                        }
                        return (IntPtr)1;
                    }
                    else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                    {
                        _f23Down = false;
                        return (IntPtr)1;
                    }
                }
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private static IntPtr GetRootForegroundWindow()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return IntPtr.Zero;
            IntPtr root = GetAncestor(fg, GA_ROOTOWNER);
            return root != IntPtr.Zero ? root : fg;
        }

        private static bool IsResizableMainWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            if ((GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return false;
            return (GetWindowLong(hWnd, GWL_STYLE) & (WS_THICKFRAME | WS_MAXIMIZEBOX)) != 0;
        }

        private static void ToggleChatGPT()
        {
            try
            {
                HashSet<uint> appPids = GetTargetProcessIds();
                IntPtr targetHwnd = FindMainWindow(appPids);

                if (targetHwnd == IntPtr.Zero)
                {
                    LaunchChatGPT();
                    return;
                }

                // Always restore the main ChatGPT window if minimized (even if the Alt+Space Companion bar currently holds focus!)
                if (IsIconic(targetHwnd))
                {
                    BringWindowToForeground(targetHwnd, true);
                    return;
                }

                IntPtr fgHwnd = GetRootForegroundWindow();
                uint fgPid = 0;
                if (fgHwnd != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(fgHwnd, out fgPid);
                }

                bool isForeground = fgHwnd != IntPtr.Zero && fgPid != 0 && appPids.Contains(fgPid) &&
                                    IsWindowVisible(fgHwnd) && !IsIconic(fgHwnd);

                if (isForeground)
                {
                    IntPtr toDismiss = IsResizableMainWindow(fgHwnd) ? fgHwnd : targetHwnd;
                    if (_closeToTray)
                    {
                        PostMessage(toDismiss, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                    else
                    {
                        ShowWindowAsync(toDismiss, SW_MINIMIZE);
                    }
                }
                else
                {
                    BringWindowToForeground(targetHwnd, false);
                }
            }
            catch { }
        }

        private static void LaunchChatGPT()
        {
            if (!string.IsNullOrEmpty(_customAumid))
            {
                LaunchViaAppsFolder(_customAumid);
                return;
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string aliasExe = Path.Combine(localAppData, @"Microsoft\WindowsApps\ChatGPT.exe");
            if (File.Exists(aliasExe))
            {
                Process.Start(new ProcessStartInfo { FileName = aliasExe, UseShellExecute = true });
                return;
            }

            string resolvedAumid = ResolveChatGptMsixAumid();
            if (!string.IsNullOrEmpty(resolvedAumid))
            {
                LaunchViaAppsFolder(resolvedAumid);
                return;
            }

            LaunchViaAppsFolder(DefaultChatGptAumid);
        }

        private static string ResolveChatGptMsixAumid()
        {
            try
            {
                using (RegistryKey repo = Registry.CurrentUser.OpenSubKey(
                    @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages", false))
                {
                    if (repo != null)
                    {
                        string[] prefixes = new[] { "OpenAI.ChatGPT-Desktop_", "OpenAI.ChatGPT_", "OpenAI.Codex_" };
                        foreach (string pref in prefixes)
                        {
                            foreach (string pkgFull in repo.GetSubKeyNames())
                            {
                                if (!pkgFull.StartsWith(pref, StringComparison.OrdinalIgnoreCase)) continue;
                                string[] parts = pkgFull.Split('_');
                                if (parts.Length < 2) continue;
                                string pfn = parts[0] + "_" + parts[parts.Length - 1];

                                using (RegistryKey pkgKey = repo.OpenSubKey(pkgFull, false))
                                {
                                    if (pkgKey == null) continue;
                                    string root = pkgKey.GetValue("PackageRootFolder") as string;
                                    if (!string.IsNullOrEmpty(root))
                                    {
                                        string mf = Path.Combine(root, "AppxManifest.xml");
                                        if (File.Exists(mf))
                                        {
                                            XmlDocument doc = new XmlDocument();
                                            doc.XmlResolver = null;
                                            using (FileStream fs = new FileStream(mf, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                                            {
                                                doc.Load(fs);
                                            }
                                            foreach (XmlNode node in doc.GetElementsByTagName("Application"))
                                            {
                                                if (node.Attributes == null || node.Attributes["Id"] == null) continue;
                                                XmlAttribute exeAttr = node.Attributes["Executable"];
                                                if (exeAttr != null && !string.IsNullOrEmpty(exeAttr.Value))
                                                {
                                                    string exeFile = Path.GetFileName(exeAttr.Value.Replace('/', '\\'));
                                                    if (string.Equals(exeFile, "ChatGPT.exe", StringComparison.OrdinalIgnoreCase))
                                                    {
                                                        return pfn + "!" + node.Attributes["Id"].Value;
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            string packagesDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            if (Directory.Exists(packagesDir))
            {
                foreach (string pattern in new[] { "OpenAI.ChatGPT-Desktop_*", "OpenAI.ChatGPT_*" })
                {
                    string[] dirs = Directory.GetDirectories(packagesDir, pattern);
                    if (dirs.Length > 0) return Path.GetFileName(dirs[0]) + "!App";
                }
            }
            return null;
        }

        private static void LaunchViaAppsFolder(string aumid)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = @"shell:AppsFolder\" + aumid,
                UseShellExecute = false
            });
        }

        private static HashSet<uint> GetTargetProcessIds()
        {
            var pids = new HashSet<uint>();
            foreach (Process p in Process.GetProcessesByName("ChatGPT"))
            {
                try { pids.Add((uint)p.Id); }
                catch { }
                finally { p.Dispose(); }
            }
            return pids;
        }

        private static IntPtr FindMainWindow(HashSet<uint> appPids)
        {
            if (appPids.Count == 0) return IntPtr.Zero;

            IntPtr bestMain = IntPtr.Zero;
            int bestScore = -1;

            EnumWindows((hWnd, lParam) =>
            {
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (!appPids.Contains(pid) || !IsWindowVisible(hWnd)) return true;

                int titleLen = GetWindowTextLength(hWnd);
                if (titleLen <= 0) return true;
                if ((GetWindowLong(hWnd, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return true;

                var classSb = new StringBuilder(128);
                GetClassName(hWnd, classSb, classSb.Capacity);
                string cls = classSb.ToString();

                if (string.Equals(cls, "IME", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "MSCTFIME UI", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "GDI+ Hook Window Class", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                int score = 10;
                // Prefer full main window over floating Alt+Space Companion bar
                if ((GetWindowLong(hWnd, GWL_STYLE) & (WS_THICKFRAME | WS_MAXIMIZEBOX)) != 0) score += 40;

                if (!IsIconic(hWnd))
                {
                    RECT r;
                    if (GetWindowRect(hWnd, out r) && (r.Right - r.Left) >= 500 && (r.Bottom - r.Top) >= 360)
                    {
                        score += 20;
                    }
                }
                else
                {
                    score += 20;
                }

                var titleSb = new StringBuilder(titleLen + 1);
                GetWindowText(hWnd, titleSb, titleSb.Capacity);
                if (titleSb.ToString().IndexOf("ChatGPT", StringComparison.OrdinalIgnoreCase) >= 0) score += 10;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestMain = hWnd;
                }
                return true;
            }, IntPtr.Zero);

            return bestMain;
        }

        private static void BringWindowToForeground(IntPtr targetHwnd, bool isMinimized)
        {
            if (isMinimized)
            {
                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                if (GetWindowPlacement(targetHwnd, ref wp) && (wp.flags & WPF_RESTORETOMAXIMIZED) != 0)
                {
                    ShowWindow(targetHwnd, SW_SHOWMAXIMIZED);
                }
                else
                {
                    ShowWindow(targetHwnd, SW_RESTORE);
                }
            }

            IntPtr fgHwnd = GetForegroundWindow();
            uint currentThread = GetCurrentThreadId();
            uint dummyPid;
            uint fgThread = fgHwnd != IntPtr.Zero ? GetWindowThreadProcessId(fgHwnd, out dummyPid) : 0;
            uint targetThread = GetWindowThreadProcessId(targetHwnd, out dummyPid);

            bool attachedFg = false;
            bool attachedTarget = false;

            try
            {
                if (fgThread != 0 && fgThread != currentThread)
                {
                    attachedFg = AttachThreadInput(currentThread, fgThread, true);
                }
                if (targetThread != 0 && targetThread != currentThread)
                {
                    attachedTarget = AttachThreadInput(currentThread, targetThread, true);
                }

                BringWindowToTop(targetHwnd);
                SetForegroundWindow(targetHwnd);
            }
            finally
            {
                if (attachedTarget) AttachThreadInput(currentThread, targetThread, false);
                if (attachedFg) AttachThreadInput(currentThread, fgThread, false);
            }
        }

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPLACEMENT
        {
            public int length, flags, showCmd;
            public POINT ptMinPosition, ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode, scanCode, flags, time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)] private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);
        [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    }
}
