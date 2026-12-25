# Netie hands: one long-lived process that looks at and acts on this computer for Pointer.
# JSON lines in, JSON lines out, stdin and stdout only: it opens no port and writes no file.
# Runs on Windows PowerShell 5.1 as it ships in Windows. README.md has the commands.
$ErrorActionPreference = 'Stop'
try {
    Add-Type -AssemblyName @('UIAutomationClient', 'UIAutomationTypes', 'WindowsBase', 'System.Drawing')
    $types = [System.Windows.Automation.AutomationElement], [System.Windows.Automation.ControlType], [System.Windows.Rect], [System.Drawing.Bitmap], [System.Linq.Enumerable]
    $refs = $types | ForEach-Object { $_.Assembly.Location } | Select-Object -Unique
    $code = @((Join-Path $PSScriptRoot 'core.cs'), (Join-Path $PSScriptRoot 'uia.cs'))
    Add-Type -LiteralPath $code -ReferencedAssemblies $refs -IgnoreWarnings
    $desk = New-Object Netie.Hands.UiaDesk
} catch {
    $why = ($_.Exception.Message -replace '[^\x20-\x7e]', ' ') -replace '["\\]', "'"
    Write-Output ('{"id":0,"ok":false,"fatal":true,"error":"the hands host could not start: ' + $why + '"}')
    exit 2
}
[Netie.Hands.Host]::Run($desk)
