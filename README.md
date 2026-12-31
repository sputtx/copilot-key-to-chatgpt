# Copilot Key to ChatGPT (Windows 11)

[![Platform](https://img.shields.io/badge/platform-Windows%2011-0078D6?logo=windows11&logoColor=white)](https://github.com/sputtx/copilot-key-to-chatgpt)
[![Dependencies](https://img.shields.io/badge/dependencies-none-brightgreen)](https://github.com/sputtx/copilot-key-to-chatgpt)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)


> [!TIP]
> **Want a Windows 11 System Tray menu to switch between AI apps anytime?**  
> Check out **[Copilot Key → AI (`copilot-key-to-ai`)](https://github.com/sputtx/copilot-key-to-ai)** (~60 KB, zero dependencies) — switch between **ChatGPT, Claude, Gemini, Antigravity, Cursor, Perplexity, LM Studio, Grok**, or any custom `.exe` / URL with one click!

Remap the dedicated **Copilot key** on Windows 11 laptops (usually next to `Alt Gr` / `Right Alt`) into an instant toggle for the **OpenAI ChatGPT desktop app**.

- **ChatGPT closed, minimized, or behind another window** → Opens or restores and focuses ChatGPT immediately (ready to type).
- **ChatGPT already in the foreground** → Minimizes ChatGPT (or optionally closes it to the tray with `-CloseToTray`).

---

## Why This Tool?

- **Automatic Microsoft Store / MSIX detection:** Automatically discovers OpenAI's ChatGPT package ID (`OpenAI.ChatGPT-Desktop_*`) on your PC during installation and at runtime — no manual path hunting.
- **Instant toggle without Windows Copilot:** Swallows the Copilot key before Windows Copilot or Search opens.
- **Zero dependencies & tiny footprint:** Compiles locally from a single C# file using Windows' built-in `.NET Framework` compiler (`csc.exe`) into a **~9 KB** native executable. No AutoHotkey, no PowerToys, no extra runtimes.
- **No Administrator privileges needed:** Installs to `%LOCALAPPDATA%\Programs\CopilotToChatGPT` with per-user autostart (`HKCU\...\Run`).
- **100% transparent & auditable:** You compile the source code yourself locally — no unsigned `.exe` downloads or SmartScreen warnings.

---

## Requirements

- **Windows 11** laptop or keyboard with a hardware **Copilot key** (sends `LWin + LShift + F23`).
- **[ChatGPT Desktop for Windows](https://openai.com/chatgpt/download/)** installed (from Microsoft Store / OpenAI).

---

## Quick Install

### Option 1: Clone with Git
```powershell
git clone https://github.com/sputtx/copilot-key-to-chatgpt.git
cd copilot-key-to-chatgpt
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

### Option 2: Download ZIP (no Git needed)
1. Click **Code → Download ZIP** on this page and extract the folder.
2. Right-click inside the extracted folder → **Open in Terminal**.
3. Run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```

Press your **Copilot key** right away to toggle ChatGPT!

### Optional: Close Window Instead of Minimizing
If you keep ChatGPT running in the background and prefer removing it from the taskbar when toggling it away:
```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -CloseToTray
```

---

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall.ps1
```

---

## How It Works (Security & Privacy)

- Uses a lightweight Win32 low-level keyboard hook (`WH_KEYBOARD_LL`) that **only** inspects virtual key `VK_F23` (`0x86`), the hardware keycode sent by Windows 11 Copilot keys (`LWin + LShift + F23`).
- Every other keystroke passes through untouched immediately — **nothing is logged, stored, or sent over the network**.
- Includes a single-instance mutex and a one-shot CLI flag (`CopilotToChatGPT.exe --toggle`) for Stream Deck or custom macros.

---

## Also in This Series

| Target App | Repository |
| --- | --- |
| **All-in-One Tray Switcher** | **[copilot-key-to-ai](https://github.com/sputtx/copilot-key-to-ai)** |
| **Google Gemini** | [copilot-key-to-gemini](https://github.com/sputtx/copilot-key-to-gemini) |
| **Google Antigravity** | [copilot-key-to-antigravity](https://github.com/sputtx/copilot-key-to-antigravity) |
| **Anthropic Claude** | [copilot-key-to-claude](https://github.com/sputtx/copilot-key-to-claude) |
| **OpenAI ChatGPT** | [copilot-key-to-chatgpt](https://github.com/sputtx/copilot-key-to-chatgpt) |

*(Tip: Run only one Copilot-key remapper at a time.)*

---

## License

[MIT](LICENSE) — free to use, modify, and share.
