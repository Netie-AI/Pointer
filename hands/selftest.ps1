# Netie hands self test. Run it on a real Windows computer: double-click SelfTest.cmd, or
#   powershell -NoProfile -ExecutionPolicy Bypass -File selftest.ps1 C:\some\folder
# It opens its own Notepad, Calculator and (if installed) a new blank Excel workbook, does a short job in each
# through the hands host, checks the real result, times it, and closes only what it opened.
# If one of those apps is already open, that part is skipped, so nothing of yours is touched.
# It writes hands-report.json and hands-report.txt into the folder. Nothing leaves this computer.
param([Parameter(Mandatory = $true)][string]$Folder)
$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path $Folder | Out-Null
$Folder = (Resolve-Path -LiteralPath $Folder).ProviderPath
$report = [ordered]@{ started = (Get-Date).ToString('s'); ok = $false; computer = [ordered]@{}; host = [ordered]@{}; apps = @(); notes = @() }
$script:p = $null
$script:next = 0

function Start-Hands {
    $i = New-Object System.Diagnostics.ProcessStartInfo
    $i.FileName = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $i.Arguments = '-NoLogo -NoProfile -NonInteractive -InputFormat None -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'host.ps1') + '"'
    $i.UseShellExecute = $false
    $i.CreateNoWindow = $true
    $i.RedirectStandardInput = $true
    $i.RedirectStandardOutput = $true
    $i.StandardOutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $script:p = [System.Diagnostics.Process]::Start($i)
}

# One request, one reply. client_ms is the whole trip as a caller feels it.
function Ask([hashtable]$Request, [int]$WaitMs = 60000) {
    $script:next++
    $Request.id = $script:next
    $bytes = [System.Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $Request -Depth 6 -Compress) + "`n")
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    $script:p.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $script:p.StandardInput.BaseStream.Flush()
    $line = $script:p.StandardOutput.ReadLineAsync()
    if (-not $line.Wait($WaitMs)) { throw "the host did not answer '$($Request.cmd)' in $WaitMs ms" }
    if ($null -eq $line.Result) { throw "the host stopped during '$($Request.cmd)'" }
    $reply = ConvertFrom-Json -InputObject $line.Result
    if ($reply.fatal) { throw $reply.error }
    if ($reply.id -ne $script:next) { throw "the host answered request $($reply.id), not $($script:next)" }
    $reply | Add-Member -NotePropertyName client_ms -NotePropertyValue ([math]::Round($clock.Elapsed.TotalMilliseconds, 1))
    return $reply
}

function Get-Refs {
    $r = Ask @{ cmd = 'windows' }
    if (-not $r.ok) { throw $r.error }
    return @($r.text -split "`n" | Where-Object { $_ -match '^w\d+ ' })
}

# A window that was not there before and matches. Never one that already existed.
function Wait-NewWindow([string[]]$Before, [string]$Pattern) {
    $old = @($Before | ForEach-Object { ($_ -split ' ')[0] })
    for ($n = 0; $n -lt 60; $n++) {
        foreach ($w in Get-Refs) {
            $id = ($w -split ' ')[0]
            if ($old -notcontains $id -and $w -match $Pattern) { return $id }
        }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

function Get-Line([string]$Text, [string]$Pattern) {
    return @($Text -split "`n" | Where-Object { $_ -match $Pattern }) | Select-Object -First 1
}

# A step with the name and role from the look, exactly as Crew and Pointer send it.
function New-Step([string]$Line, [string]$Act, [string]$Text) {
    if ($Line -notmatch '^[+~]? ?(r\d+) (\S+) ("(?:[^"\\]|\\.)*")') { throw "cannot read the line: $Line" }
    $s = @{ ref = $Matches[1]; role = $Matches[2]; act = $Act }
    $s.name = (ConvertFrom-Json -InputObject ('{"v":' + $Matches[3] + '}')).v
    if ($PSBoundParameters.ContainsKey('Text')) { $s.text = $Text }
    return $s
}

function Get-Median($Values) {
    $v = @($Values | Sort-Object)
    if ($v.Count -eq 0) { return $null }
    return $v[[int][math]::Floor(($v.Count - 1) / 2)]
}

# Ten full looks and ten "what changed" looks.
function Measure-Looks([string]$Window) {
    $full = @(); $diff = @(); $chars = 0; $diffChars = 0; $last = $null
    for ($n = 0; $n -lt 10; $n++) {
        $r = Ask @{ cmd = 'see'; window = $Window }
        if (-not $r.ok) { throw $r.error }
        $full += $r.client_ms; $chars = $r.text.Length; $last = $r.look
    }
    for ($n = 0; $n -lt 10; $n++) {
        $r = Ask @{ cmd = 'see'; window = $Window; since = $last }
        if (-not $r.ok) { throw $r.error }
        $diff += $r.client_ms; $diffChars = $r.text.Length; $last = $r.look
    }
    return [ordered]@{
        look_ms_median = Get-Median $full; look_ms_max = ($full | Measure-Object -Maximum).Maximum
        look_chars = $chars; look_tokens_estimate = [int][math]::Ceiling($chars / 4)
        changes_ms_median = Get-Median $diff; changes_chars = $diffChars; changes_tokens_estimate = [int][math]::Ceiling($diffChars / 4)
    }
}

function New-Result([string]$App) { return [ordered]@{ app = $App; result = 'failed'; why = ''; steps = 0; step_ms = @(); how = @(); looks = $null } }

# One list of steps for the window of this look, named as the person would have read it.
function Do-Steps($See, $Steps) {
    if ($See.text -notmatch '^look \S+ (w\d+) ("(?:[^"\\]|\\.)*") (\S+)') { throw 'cannot read the look' }
    $in = @{ window = $Matches[1]; proc = $Matches[3] }
    $in.title = (ConvertFrom-Json -InputObject ('{"v":' + $Matches[2] + '}')).v
    return Ask @{ cmd = 'do'; look = $See.look; in = $in; steps = @($Steps) }
}

function Add-Do($Result, $Reply) {
    $Result.steps += @($Reply.steps).Count
    foreach ($s in @($Reply.steps)) { if ($s) { $Result.step_ms += $s.ms; $Result.how += $s.how } }
    if (-not $Reply.ok) { throw ('the steps stopped: ' + $Reply.stopped + $Reply.error) }
}

function Test-Notepad {
    $t = New-Result 'Notepad'
    if (Get-Process -Name notepad -ErrorAction SilentlyContinue) { $t.result = 'skipped'; $t.why = 'Notepad was already open'; return $t }
    $base = 'hands-selftest-' + [guid]::NewGuid().ToString('N').Substring(0, 8)
    $file = Join-Path $Folder ($base + '.txt')
    [System.IO.File]::WriteAllText($file, '')
    $tabs = 0
    try {
        $before = Get-Refs
        Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\notepad.exe') -ArgumentList ('"' + $file + '"')
        $w = Wait-NewWindow $before $base
        if (-not $w) { throw 'the new Notepad window was not found' }
        Start-Sleep -Milliseconds 700
        $t.looks = Measure-Looks $w
        $see = Ask @{ cmd = 'see'; window = $w }
        $tabs = @($see.text -split "`n" | Where-Object { $_ -match '^r\d+ tab ' }).Count
        if ($tabs -gt 1) { throw 'Notepad brought back tabs of yours, so nothing was typed' }
        $box = Get-Line $see.text '^r\d+ (document|edit) '
        if (-not $box) { throw 'no text box in the look' }
        $words = 'Netie hands self test: 12 + 3 = 15.'
        Add-Do $t (Do-Steps $see @((New-Step $box 'type' $words)))
        # A second piece at the end: in an editor this goes in by keys, so both ways of writing are tried.
        $see = Ask @{ cmd = 'see'; window = $w }
        $more = ' Added at the end, 22 Dec: RM 1,234.50 aabbccc'
        Add-Do $t (Do-Steps $see @((New-Step (Get-Line $see.text '^r\d+ (document|edit) ') 'add' $more)))
        $words += $more
        $see = Ask @{ cmd = 'see'; window = $w }
        Add-Do $t (Do-Steps $see @(@{ window = $w; act = 'key'; text = 'ctrl+s' }))
        $saved = ''
        for ($n = 0; $n -lt 20 -and $saved -ne $words; $n++) { Start-Sleep -Milliseconds 150; $saved = [System.IO.File]::ReadAllText($file).Trim() }
        if ($saved -ne $words) { throw "the saved file does not hold the text (it holds $($saved.Length) characters)" }
        $t.result = 'passed'; $t.why = 'typed, saved with Ctrl+S, and the file on disk holds the exact text'
    } catch { $t.why = $_.Exception.Message }
    finally {
        if ($tabs -gt 1) { $report.notes += 'Notepad was left open because it brought back tabs of yours.' }
        else {
            Get-Process -Name notepad -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -like "*$base*" } | ForEach-Object { [void]$_.CloseMainWindow() }
            Start-Sleep -Milliseconds 800
            Remove-Item -LiteralPath $file -ErrorAction SilentlyContinue
        }
    }
    return $t
}

function Test-Calculator {
    $t = New-Result 'Calculator'
    $names = 'CalculatorApp', 'Calculator', 'win32calc'
    if (Get-Process -Name $names -ErrorAction SilentlyContinue) { $t.result = 'skipped'; $t.why = 'Calculator was already open'; return $t }
    if (-not (Get-Command calc.exe -ErrorAction SilentlyContinue)) { $t.result = 'skipped'; $t.why = 'Calculator is not installed'; return $t }
    try {
        $before = Get-Refs
        Add-Do $t (Ask @{ cmd = 'do'; steps = @(@{ app = 'calculator'; act = 'start' }) })
        $w = Wait-NewWindow $before ' (CalculatorApp|Calculator|win32calc)( \[front\])?$'
        if (-not $w) { throw 'the new Calculator window was not found' }
        Start-Sleep -Milliseconds 1200
        $t.looks = Measure-Looks $w
        $steps = @()
        # Automation ids, so any display language works. The second is the older Calculator on Windows Server.
        foreach ($ids in @('num1Button', '131'), @('num2Button', '132'), @('plusButton', '93'), @('num3Button', '133'), @('equalButton', '121')) {
            $line = $null
            foreach ($id in $ids) {
                $see = Ask @{ cmd = 'see'; window = $w; find = $id }
                $line = Get-Line $see.text '^r\d+ button '
                if ($line) { break }
            }
            if (-not $line) {
                $see = Ask @{ cmd = 'see'; window = $w }
                throw ("no $($ids[0]) button (is Calculator in Standard mode?). It shows: " + ($see.text -replace "`n", ' | '))
            }
            $steps += New-Step $line 'press'
        }
        Add-Do $t (Do-Steps $see $steps)
        $see = Ask @{ cmd = 'see'; window = $w }
        if (-not (Get-Line $see.text '^r\d+ text .*\b15\b')) { throw ('the display does not say 15. It shows: ' + ($see.text -replace "`n", ' | ')) }
        $t.result = 'passed'; $t.why = 'pressed 1 2 + 3 = and the display says 15'
    } catch { $t.why = $_.Exception.Message }
    finally {
        # None was running before this test, so every one of these is ours.
        $mine = @(Get-Process -Name $names -ErrorAction SilentlyContinue)
        $mine | ForEach-Object { [void]$_.CloseMainWindow() }
        Start-Sleep -Milliseconds 800
        $mine | Where-Object { -not $_.HasExited } | Stop-Process -ErrorAction SilentlyContinue
    }
    return $t
}

function Test-Excel {
    $t = New-Result 'Excel'
    if (-not (Test-Path -Path 'Registry::HKEY_CLASSES_ROOT\Excel.Application')) { $t.result = 'skipped'; $t.why = 'Excel is not installed'; return $t }
    if (Get-Process -Name EXCEL -ErrorAction SilentlyContinue) { $t.result = 'skipped'; $t.why = 'Excel was already open'; return $t }
    $xl = $null; $book = $null; $sheet = $null
    try {
        $before = Get-Refs
        $xl = New-Object -ComObject Excel.Application
        $xl.DisplayAlerts = $false
        $xl.Visible = $true
        $book = $xl.Workbooks.Add()
        $sheet = $book.Worksheets.Item(1)
        $w = Wait-NewWindow $before ' EXCEL( \[front\])?$'
        if (-not $w) { throw 'the new Excel window was not found' }
        Start-Sleep -Milliseconds 1200
        $t.looks = Measure-Looks $w
        foreach ($cell in @(@('A1', '1200'), @('A2', '34'), @('A3', '=A1+A2'))) {
            $see = Ask @{ cmd = 'see'; window = $w; find = $cell[0] }
            $line = Get-Line $see.text ('^r\d+ (cell|edit) "([^"]* )?' + $cell[0] + '"')
            if (-not $line) { throw "cell $($cell[0]) is not in the look" }
            Add-Do $t (Do-Steps $see @((New-Step $line 'type' $cell[1])))
        }
        $sum = $null
        for ($n = 0; $n -lt 20 -and $sum -ne 1234; $n++) { try { $sum = $sheet.Range('A3').Value2 } catch { } ; Start-Sleep -Milliseconds 150 }
        if ($sum -ne 1234) { throw "Excel itself says A3 is '$sum', not 1234" }
        $t.result = 'passed'; $t.why = 'filled A1, A2 and a formula in A3, and Excel itself says 1234'
    } catch { $t.why = $_.Exception.Message }
    finally {
        if ($book) { try { [void]$book.Close($false) } catch { } }
        if ($xl) { try { [void]$xl.Quit() } catch { } }
        foreach ($o in $sheet, $book, $xl) { if ($o) { [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($o) } }
    }
    return $t
}

try {
    Add-Type -Namespace NetieTest -Name Screen -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);'
    [void][NetieTest.Screen]::SetProcessDPIAware()
    $wide = [NetieTest.Screen]::GetSystemMetrics(0); $high = [NetieTest.Screen]::GetSystemMetrics(1)
    # A picture is priced by its size: about width x height / 750 tokens after it is shrunk to 1568 on its long side.
    $k = [math]::Min(1.0, 1568 / [math]::Max($wide, $high))
    $picture = [int][math]::Ceiling(($wide * $k) * ($high * $k) / 750)
    $report.computer = [ordered]@{
        windows = [System.Environment]::OSVersion.Version.ToString(); powershell = $PSVersionTable.PSVersion.ToString()
        language = (Get-Culture).Name; screen = "$wide x $high"; screen_picture_tokens_estimate = $picture
    }
    $clock = [System.Diagnostics.Stopwatch]::StartNew()
    Start-Hands
    $hello = Ask @{ cmd = 'hello' }
    if (-not $hello.ok) { throw $hello.error }
    $report.host = [ordered]@{ start_ms = [int]$clock.ElapsedMilliseconds; version = $hello.version }
    $first = Get-Refs
    foreach ($test in 'Test-Notepad', 'Test-Calculator', 'Test-Excel') {
        $t = @(& $test)[-1]
        $t.step_ms_median = Get-Median $t.step_ms
        $report.apps += $t
        Write-Host ('{0,-11} {1,-8} {2}' -f $t.app, $t.result, $t.why)
        if ($script:p.HasExited) { $report.notes += "The host stopped during $($t.app) and was started again."; Start-Hands; [void](Ask @{ cmd = 'hello' }) }
    }
    if ($report.notes.Count -eq 0) {
        $now = @(Get-Refs | ForEach-Object { ($_ -split ' ')[0] })
        $report.your_windows_still_open = @($first | Where-Object { $now -notcontains ($_ -split ' ')[0] }).Count -eq 0
    }
    $passed = @($report.apps | Where-Object { $_.result -eq 'passed' })
    $report.ok = $passed.Count -gt 0 -and @($report.apps | Where-Object { $_.result -eq 'failed' }).Count -eq 0
} catch {
    $report.notes += ('Stopped: ' + $_.Exception.Message)
} finally {
    if ($script:p -and -not $script:p.HasExited) {
        $script:p.StandardInput.Close()
        if (-not $script:p.WaitForExit(3000)) { $script:p.Kill() }
    }
}

$lines = @('Netie hands self test  ' + $report.started, '')
$lines += 'Result: ' + $(if ($report.ok) { 'passed (skipped parts are not tested)' } else { 'FAILED' })
foreach ($k in $report.computer.Keys) { $lines += ('  {0}: {1}' -f $k, $report.computer[$k]) }
if ($report.host.start_ms) { $lines += "  host start: $($report.host.start_ms) ms, once" }
foreach ($t in $report.apps) {
    $lines += ''
    $lines += ('{0}: {1}. {2}' -f $t.app, $t.result, $t.why)
    if ($t.looks) {
        $l = $t.looks
        $lines += "  one look: $($l.look_ms_median) ms (slowest $($l.look_ms_max)), $($l.look_chars) characters, about $($l.look_tokens_estimate) tokens"
        $lines += "  what changed: $($l.changes_ms_median) ms, $($l.changes_chars) characters, about $($l.changes_tokens_estimate) tokens"
        if ($report.computer.screen_picture_tokens_estimate) { $lines += "  a full screen picture instead: about $($report.computer.screen_picture_tokens_estimate) tokens" }
    }
    if ($t.steps) { $lines += "  steps: $($t.steps), middle one $($t.step_ms_median) ms, done by: $(($t.how | Select-Object -Unique) -join ', ')" }
}
if ($report.notes.Count) { $lines += ''; $lines += $report.notes }
$lines += ''
$lines += 'Token counts are estimates: characters / 4 for a look, width x height / 750 for a picture.'
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Folder 'hands-report.json') -Encoding UTF8
$lines | Set-Content -LiteralPath (Join-Path $Folder 'hands-report.txt') -Encoding UTF8
Write-Host ''
$lines | ForEach-Object { Write-Host $_ }
if ($report.ok) { exit 0 } else { exit 1 }
