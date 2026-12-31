$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
if ([System.Windows.Forms.MessageBox]::Show('Remove NexDrop? Received files and your device settings will be kept.', 'Uninstall NexDrop', 'YesNo', 'Question') -ne 'Yes') { exit }
$destination = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'Programs\NexDrop'))
if ([IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') -ne $destination.TrimEnd('\')) { throw 'Unexpected install location.' }
$running = Get-Process -Name dotnet -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $destination '.runtime\dotnet.exe') }
if ($running) { [System.Windows.Forms.MessageBox]::Show('Close NexDrop first, then run Uninstall again.', 'NexDrop'); exit 1 }
$desktopLink = Join-Path ([Environment]::GetFolderPath('Desktop')) 'NexDrop.lnk'
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'NexDrop'
if (Test-Path -LiteralPath $desktopLink) { Remove-Item -LiteralPath $desktopLink -Force }
if (Test-Path -LiteralPath $menu) { Remove-Item -LiteralPath $menu -Recurse -Force }
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NexDrop'
if (Test-Path $key) { Remove-Item -LiteralPath $key -Recurse -Force }
Remove-Item -LiteralPath $destination -Recurse -Force
[System.Windows.Forms.MessageBox]::Show('NexDrop has been removed.', 'NexDrop')
