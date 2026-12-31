param([Parameter(Mandatory=$true)][string]$Payload)
$ErrorActionPreference = 'Stop'
$destination = Join-Path $env:LOCALAPPDATA 'Programs\NexDrop'
try {
    $running = Get-Process -Name dotnet -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $destination '.runtime\dotnet.exe') }
    if ($running) { throw 'Close NexDrop before installing an update.' }
    New-Item -ItemType Directory -Force $destination | Out-Null
    Expand-Archive -LiteralPath $Payload -DestinationPath $destination -Force
    $shell = New-Object -ComObject WScript.Shell
    $startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'NexDrop'
    New-Item -ItemType Directory -Force $startMenu | Out-Null
    foreach ($linkPath in @((Join-Path ([Environment]::GetFolderPath('Desktop')) 'NexDrop.lnk'), (Join-Path $startMenu 'NexDrop.lnk'))) {
        $shortcut = $shell.CreateShortcut($linkPath)
        $shortcut.TargetPath = Join-Path $destination 'NexDrop.exe'
        $shortcut.WorkingDirectory = $destination
        $shortcut.Save()
    }
    $uninstall = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $destination 'Uninstall.ps1') + '"'
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NexDrop'
    New-Item -Path $key -Force | Out-Null
    New-ItemProperty -Path $key -Name DisplayName -Value 'NexDrop' -Force | Out-Null
    New-ItemProperty -Path $key -Name DisplayVersion -Value '1.2.0' -Force | Out-Null
    New-ItemProperty -Path $key -Name Publisher -Value 'NexDrop' -Force | Out-Null
    New-ItemProperty -Path $key -Name InstallLocation -Value $destination -Force | Out-Null
    New-ItemProperty -Path $key -Name UninstallString -Value $uninstall -Force | Out-Null
    New-ItemProperty -Path $key -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $key -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
    exit 0
} catch { exit 1 }
