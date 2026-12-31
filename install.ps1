<#
.SYNOPSIS
    Compiles and installs CopilotToChatGPT locally for the current Windows user (no admin rights required).
.PARAMETER CloseToTray
    Optional. Send WM_CLOSE (hide/close window) instead of minimizing when ChatGPT is in the foreground.
#>
param(
    [switch]$CloseToTray
)

$ErrorActionPreference = 'Stop'

$sourceFile = Join-Path $PSScriptRoot 'CopilotToChatGPT.cs'
if (-not (Test-Path $sourceFile)) {
    throw "Could not find CopilotToChatGPT.cs next to install.ps1."
}

$cscCandidates = @(
    "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    "$env:SystemRoot\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
$csc = $cscCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $csc) {
    throw "Could not find .NET Framework csc.exe on this machine."
}

# Detect installed ChatGPT Start AppUserModelID automatically if available
$detectedAumid = $null
try {
    $app = Get-StartApps -ErrorAction SilentlyContinue | Where-Object { $_.Name -eq 'ChatGPT' -or $_.AppID -like 'OpenAI.ChatGPT*' } | Select-Object -First 1
    if ($app -and $app.AppID) {
        $detectedAumid = $app.AppID
        Write-Host "Detected ChatGPT app ID: $detectedAumid" -ForegroundColor DarkGray
    }
} catch {}

if (-not $detectedAumid) {
    Write-Warning "ChatGPT Desktop app was not detected yet. Install ChatGPT from the Microsoft Store, then press the Copilot key."
}

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\CopilotToChatGPT'
$targetExe  = Join-Path $installDir 'CopilotToChatGPT.exe'
$targetSrc  = Join-Path $installDir 'CopilotToChatGPT.cs'

New-Item -Path $installDir -ItemType Directory -Force | Out-Null

Get-Process -Name 'CopilotToChatGPT' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

Write-Host "Compiling CopilotToChatGPT.exe locally..." -ForegroundColor Cyan
& $csc /nologo /target:winexe /optimize+ /reference:System.Windows.Forms.dll /reference:System.Xml.dll /out:$targetExe $sourceFile
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE."
}

Copy-Item -Path $sourceFile -Destination $targetSrc -Force

$extraArgs = @()
if ($CloseToTray) { $extraArgs += '--close-to-tray' }
if ($detectedAumid) { $extraArgs += "--aumid `"$detectedAumid`"" }
$argString = $extraArgs -join ' '

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runValue = if ($argString) { "`"$targetExe`" $argString" } else { "`"$targetExe`"" }
Set-ItemProperty -Path $runKey -Name 'CopilotToChatGPT' -Value $runValue

if ($argString) {
    Start-Process -FilePath $targetExe -ArgumentList $argString
} else {
    Start-Process -FilePath 'explorer.exe' -ArgumentList "`"$targetExe`""
}

Start-Sleep -Seconds 1
$proc = Get-Process -Name 'CopilotToChatGPT' -ErrorAction SilentlyContinue
if ($proc) {
    Write-Host "`nInstalled and running! (PID: $($proc.Id))" -ForegroundColor Green
    Write-Host "Location : $targetExe"
    Write-Host "Mode     : $(if ($CloseToTray) { 'Close to tray (WM_CLOSE)' } else { 'Minimize / Restore (default)' })"
    Write-Host "Autostart: Enabled for current user"
    Write-Host "`nPress your Copilot key to toggle ChatGPT!" -ForegroundColor Green
} else {
    Write-Warning "Installed to $targetExe, but the background process was not detected. Try launching it manually."
}
