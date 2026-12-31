<#
.SYNOPSIS
    Stops CopilotToChatGPT, removes autostart, and deletes installed files.
#>

$ErrorActionPreference = 'SilentlyContinue'

Write-Host "Stopping CopilotToChatGPT..." -ForegroundColor Cyan
Get-Process -Name 'CopilotToChatGPT' | Stop-Process -Force
Start-Sleep -Milliseconds 300

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Get-ItemProperty -Path $runKey -Name 'CopilotToChatGPT') {
    Remove-ItemProperty -Path $runKey -Name 'CopilotToChatGPT'
    Write-Host "Removed autostart entry." -ForegroundColor Green
}

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\CopilotToChatGPT'
if (Test-Path $installDir) {
    Remove-Item -Path $installDir -Recurse -Force
    Write-Host "Removed $installDir." -ForegroundColor Green
}

Write-Host "`nCopilotToChatGPT has been completely uninstalled." -ForegroundColor Green
