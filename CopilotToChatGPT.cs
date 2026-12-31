// CopilotToChatGPT — Remap the Windows 11 Copilot key (Win+Shift+F23) to toggle the OpenAI ChatGPT desktop app.
// Automatically detects the Microsoft Store / MSIX package and supports optional custom AUMID or close-to-tray mode.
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

namespace CopilotToChatGPT
{
    static class Program
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int VK_F23 = 0x86; // Standard hardware keycode sent by the Windows 11 Copilot key (LWin+LShift+F23)
        private const uint LLKHF_INJECTED = 0x10;
        private const int WM_TOGGLE_APP = 0x8001;
        private const uint WM_CLOSE = 0x0010;

        private const int SW_SHOW = 5;
        private const int SW_MINIMIZE = 6;
        private const int SW_RESTORE = 9;

        private static IntPtr _hookId = IntPtr.Zero;
        private static LowLevelKeyboardProc _hookProc;
        private static MessageWindow _msgWindow;
        private static bool _f23Down = false;
        private static int _lastTriggerTick = 0;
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
                _hookId = SetHook(_hookProc);

                try
                {
                    Application.Run();
                }
                finally
                {
                    if (_hookId != IntPtr.Zero)
                    {
                        UnhookWindowsHookEx(_hookId);
                    }
                    _msgWindow.DestroyHandle();
                }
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
                    ToggleChatGPT();
                    return;
                }
                base.WndProc(ref m);
            }
        }

        private static IntPtr SetHook(LowLevelKeyboardProc proc)
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                return SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                KBDLLHOOKSTRUCT kbd = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if (kbd.vkCode == VK_F23 && (kbd.flags & LLKHF_INJECTED) == 0)
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                    {
                        int now = Environment.TickCount;
                        if (!_f23Down && unchecked(now - _lastTriggerTick) > 250)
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

        private static void ToggleChatGPT()
        {
            try
            {
                HashSet<uint> appPids = GetTargetProcessIds();
                IntPtr appHwnd = FindMainWindow(appPids);

                if (appHwnd == IntPtr.Zero)
                {
                    LaunchChatGPT();
                    return;
                }

                bool isMinimized = IsIconic(appHwnd);
                IntPtr fgHwnd = GetForegroundWindow();
                uint fgPid = 0;
                if (fgHwnd != IntPtr.Zero)
                {
                    GetWindowThreadProcessId(fgHwnd, out fgPid);
                }

                bool isForeground = (fgHwnd == appHwnd) || (fgPid != 0 && appPids.Contains(fgPid));

                if (!isMinimized && isForeground)
                {
                    if (_closeToTray)
                    {
                        PostMessage(appHwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                    else
                    {
                        ShowWindow(appHwnd, SW_MINIMIZE);
                    }
                }
                else
                {
                    BringWindowToForeground(appHwnd, isMinimized);
                }
            }
            catch
            {
                // Ignore transient errors in background hook handler
            }
        }

        private static void LaunchChatGPT()
        {
            // 1. Explicit AUMID detected at install time
            if (!string.IsNullOrEmpty(_customAumid))
            {
                LaunchViaAppsFolder(_customAumid);
                return;
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            // 2. App Execution Alias if registered
            string aliasExe = Path.Combine(localAppData, @"Microsoft\WindowsApps\ChatGPT.exe");
            if (File.Exists(aliasExe))
            {
                Process.Start(new ProcessStartInfo { FileName = aliasExe, UseShellExecute = true });
                return;
            }

            // 3. Dynamically discover OpenAI ChatGPT MSIX Package Family Name
            string packagesDir = Path.Combine(localAppData, "Packages");
            if (Directory.Exists(packagesDir))
            {
                string[] patterns = new[] { "OpenAI.ChatGPT-Desktop_*", "OpenAI.ChatGPT_*" };
                foreach (string pattern in patterns)
                {
                    string[] pkgs = Directory.GetDirectories(packagesDir, pattern);
                    if (pkgs.Length > 0)
                    {
                        string pfn = Path.GetFileName(pkgs[0]);
                        LaunchViaAppsFolder(pfn + "!App");
                        return;
                    }
                }
            }

            // 4. Fallback to standard Microsoft Store AppUserModelId
            LaunchViaAppsFolder(DefaultChatGptAumid);
        }

        private static void LaunchViaAppsFolder(string aumid)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = @"shell:AppsFolder\" + aumid,
                UseShellExecute = true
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
            if (appPids.Count == 0)
            {
                return IntPtr.Zero;
            }

            IntPtr preferred = IntPtr.Zero;
            IntPtr fallback = IntPtr.Zero;

            EnumWindows((hWnd, lParam) =>
            {
                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (!appPids.Contains(pid) || !IsWindowVisible(hWnd))
                {
                    return true;
                }

                int titleLen = GetWindowTextLength(hWnd);
                if (titleLen <= 0)
                {
                    return true;
                }

                var classSb = new StringBuilder(128);
                GetClassName(hWnd, classSb, classSb.Capacity);
                string cls = classSb.ToString();

                if (string.Equals(cls, "IME", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "MSCTFIME UI", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "GDI+ Hook Window Class", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                var titleSb = new StringBuilder(titleLen + 1);
                GetWindowText(hWnd, titleSb, titleSb.Capacity);
                string title = titleSb.ToString();

                if (title.IndexOf("ChatGPT", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    preferred = hWnd;
                    return false;
                }

                if (fallback == IntPtr.Zero)
                {
                    fallback = hWnd;
                }

                return true;
            }, IntPtr.Zero);

            return preferred != IntPtr.Zero ? preferred : fallback;
        }

        private static void BringWindowToForeground(IntPtr targetHwnd, bool isMinimized)
        {
            if (isMinimized)
            {
                ShowWindow(targetHwnd, SW_RESTORE);
            }
            else
            {
                ShowWindow(targetHwnd, SW_SHOW);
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

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
    }
}
