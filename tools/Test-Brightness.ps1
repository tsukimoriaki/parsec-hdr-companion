param([Parameter(Mandatory)][string]$ApplicationDirectory)
$ErrorActionPreference = 'Stop'

$exe = [IO.Path]::Combine($ApplicationDirectory, 'ParsecHdrCompanion.exe')
$response = [IO.Path]::Combine($ApplicationDirectory, 'command-result.json')
$selection = [IO.Path]::Combine($ApplicationDirectory, 'test-selection.json')
$parsecLog = [IO.Path]::Combine($ApplicationDirectory, 'parsec-test.log')
[IO.File]::WriteAllText($parsecLog, '')

function Invoke-Assistant([string]$Command, $Settings = $null) {
    $argsRecord = @('--ctl', $Command, ('"' + $response + '"'))
    if ($null -ne $Settings) {
        [IO.File]::WriteAllText($selection, ($Settings | ConvertTo-Json -Compress))
        $argsRecord += ('"' + $selection + '"')
    }
    [IO.File]::Delete($response)
    $cmd = Start-Process -FilePath $exe -ArgumentList $argsRecord -WindowStyle Hidden -Wait -PassThru
    if (![IO.File]::Exists($response)) { throw "Missing command response for $Command ($($cmd.ExitCode))." }
    $state = [IO.File]::ReadAllText($response) | ConvertFrom-Json
    if ($cmd.ExitCode -ne 0 -or $state.Error) { throw "$Command failed. $($state.Error)" }
    $state
}

function Wait-WhiteLevel([int]$Expected) {
    $deadline = [DateTime]::UtcNow.AddSeconds(9)
    do {
        $current = (Invoke-Assistant refresh).Screens | Where-Object HdrActive | Select-Object -First 1
        if ($current.WhiteLevel -eq $Expected) { return }
        Start-Sleep -Milliseconds 300
    } until ([DateTime]::UtcNow -ge $deadline)
    throw "Expected raw SDR white $Expected, last read $($current.WhiteLevel)."
}

function Add-GuestEvent([string]$Change) {
    $now = [DateTime]::Now.ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
    [IO.File]::AppendAllText($parsecLog, "[I $now] Integration#1 $Change.$([Environment]::NewLine)")
}

$background = Start-Process -FilePath $exe -ArgumentList '--background' -WorkingDirectory $ApplicationDirectory -WindowStyle Hidden -PassThru
$original = $null
$target = $null
try {
    Start-Sleep -Milliseconds 1000
    $background.Refresh()
    if ($background.HasExited) { throw "Background closed before integration testing ($($background.ExitCode))." }
    $initial = Invoke-Assistant status
    if ($initial.WorkerId -ne $background.Id) { throw 'A different worker owns the session.' }
    $screens = @($initial.Screens | Where-Object HdrActive)
    if ($screens.Count -ne 1 -or $null -eq $screens[0].WhiteLevel) { throw 'The test requires exactly one active HDR target.' }
    $target = $screens[0]
    $original = [int]$target.WhiteLevel
    $originalNits = [int]($original * 80 / 1000)
    if ($originalNits -lt 80 -or $originalNits -gt 480 -or $original % 50 -ne 0) { throw 'The current level must be representable as a Windows preset.' }
    $remoteNits = if ($originalNits -gt 80) { $originalNits - 4 } else { 84 }
    $fixedNits = if ($originalNits -lt 480) { $originalNits + 4 } else { 472 }
    $remoteRaw = [int]($remoteNits * 1000 / 80)
    $fixedRaw = [int]($fixedNits * 1000 / 80)
    $options = [ordered]@{
        DisplayPath = $target.DevicePath
        LogPath = $parsecLog
        RemoteNits = $remoteNits
        DisconnectNits = $fixedNits
        UseDisconnectPreset = $false
    }

    $english = Invoke-Assistant language @{ Language = 1 }
    if ($english.Settings.Language -ne 1 -or $english.Status -ne 'Switching paused') {
        throw 'The worker did not switch to English.'
    }

    $null = Invoke-Assistant preview $options
    Wait-WhiteLevel $remoteRaw
    Wait-WhiteLevel $original
    'PASS: 5-second preview and original-value recovery'

    $null = Invoke-Assistant arm $options
    Add-GuestEvent connected
    Wait-WhiteLevel $remoteRaw
    Add-GuestEvent disconnected
    Wait-WhiteLevel $original
    $null = Invoke-Assistant pause
    'PASS: Parsec events triggered actual change and original-value recovery'

    $null = Invoke-Assistant arm $options
    Add-GuestEvent connected
    Wait-WhiteLevel $remoteRaw
    $secondRemoteNits = if ($remoteNits -ge 88) { $remoteNits - 8 } else { $remoteNits + 8 }
    $options.RemoteNits = $secondRemoteNits
    $options.UseDisconnectPreset = $true
    $adjusted = Invoke-Assistant save $options
    if (!$adjusted.Armed -or $adjusted.Settings.LogPath -ne 'parsec-test.log') {
        throw 'Live edits did not preserve switching or normalize the portable log path.'
    }
    Wait-WhiteLevel ([int]($secondRemoteNits * 1000 / 80))
    $null = Invoke-Assistant pause
    Wait-WhiteLevel $original
    Add-GuestEvent disconnected
    $options.RemoteNits = $remoteNits
    $options.UseDisconnectPreset = $false
    'PASS: live preset change followed by pause recovered the original level even with a fixed disconnect preset'

    $null = Invoke-Assistant preview $options
    Wait-WhiteLevel $remoteRaw
    $journal = [IO.Path]::Combine($ApplicationDirectory, 'data', 'restore.json')
    if (![IO.File]::Exists($journal)) { throw 'Preview did not write its restore record.' }
    Stop-Process -Id $background.Id -ErrorAction Stop
    if (!$background.WaitForExit(5000)) { throw 'Integration worker did not stop.' }
    $background = Start-Process -FilePath $exe -ArgumentList '--background' -WorkingDirectory $ApplicationDirectory -WindowStyle Hidden -PassThru
    Start-Sleep -Milliseconds 1000
    Wait-WhiteLevel $original
    $restarted = Invoke-Assistant status
    if ($restarted.Settings.Language -ne 1 -or $restarted.Status -ne 'Switching paused') {
        throw 'The language did not persist in the portable settings.'
    }
    if ([IO.File]::Exists($journal)) { throw 'Successful recovery left a pending record.' }
    'PASS: restart recovered the original value after an interrupted preview'

    $options.UseDisconnectPreset = $true
    $null = Invoke-Assistant arm $options
    Add-GuestEvent connected
    Wait-WhiteLevel $remoteRaw
    Add-GuestEvent disconnected
    Wait-WhiteLevel $fixedRaw
    'PASS: last disconnection applied the fixed preset and read it back'
}
finally {
    $background.Refresh()
    if (!$background.HasExited) {
        try {
            $null = Invoke-Assistant pause
            if ($null -ne $original -and $null -ne $target) {
                $level = (Invoke-Assistant refresh).Screens | Where-Object DevicePath -eq $target.DevicePath
                if ($level.WhiteLevel -ne $original) {
                    $options.UseDisconnectPreset = $true
                    $options.DisconnectNits = $originalNits
                    $null = Invoke-Assistant arm $options
                    Add-GuestEvent connected
                    Wait-WhiteLevel $remoteRaw
                    Add-GuestEvent disconnected
                    Wait-WhiteLevel $original
                    $null = Invoke-Assistant pause
                }
                "PASS: $($target.Name) restored to original $originalNits nits"
            }
        }
        finally {
            $null = Invoke-Assistant quit
            if (!$background.WaitForExit(5000)) { throw 'Integration worker did not exit.' }
        }
    }
}
