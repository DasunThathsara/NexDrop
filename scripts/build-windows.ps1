param([string]$Mingw = 'C:\msys64\ucrt64\bin', [string]$Dotnet = 'C:\Program Files\dotnet')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$build = Join-Path $root 'build\windows'
$app = Join-Path $build 'NexDrop'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $build, $app, $dist | Out-Null
function Run([string]$Exe, [string[]]$Arguments) { & $Exe @Arguments; if ($LASTEXITCODE -ne 0) { throw "$Exe failed ($LASTEXITCODE)" } }
Run 'dotnet' @('build', "$root\windows\NexDrop\NexDrop.csproj", '-c', 'Release', '--ignore-failed-sources', '-p:UseSharedCompilation=false', '--disable-build-servers')
$output = Join-Path $root 'windows\NexDrop\bin\Release\net11.0-windows'
Copy-Item "$output\NexDrop.dll", "$output\NexDrop.deps.json", "$output\NexDrop.runtimeconfig.json" -Destination $app -Force
Copy-Item "$root\vendor\windows\BouncyCastle.Cryptography.dll", "$root\vendor\LICENSE-BouncyCastle.md" -Destination $app -Force
# Ship an isolated copy of the installed, official runtime: no global .NET install is required.
$runtime = Join-Path $app '.runtime'
New-Item -ItemType Directory -Force "$runtime\shared\Microsoft.NETCore.App", "$runtime\shared\Microsoft.WindowsDesktop.App", "$runtime\host\fxr" | Out-Null
Copy-Item "$Dotnet\dotnet.exe" $runtime -Force
foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.WindowsDesktop.App')) {
    $version = Get-ChildItem "$Dotnet\shared\$framework" -Directory | Where-Object Name -Like '11.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    if (!$version) { throw "Install the .NET 11 Desktop Runtime before packaging." }
    Copy-Item -LiteralPath $version.FullName -Destination "$runtime\shared\$framework" -Recurse -Force
}
$hostVersion = Get-ChildItem "$Dotnet\host\fxr" -Directory | Where-Object Name -Like '11.*' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
Copy-Item -LiteralPath $hostVersion.FullName -Destination "$runtime\host\fxr" -Recurse -Force
Copy-Item "$root\windows\packaging\Uninstall.ps1" $app -Force
Copy-Item "$root\README.md" $app -Force
Copy-Item "$root\VALIDATION.md" $app -Force
$env:PATH = "$Mingw;$env:PATH"
Run "$Mingw\g++.exe" @('-std=c++17', '-O2', '-static', '-municode', '-mwindows', "$root\windows\packaging\launcher.cpp", '-o', "$app\NexDrop.exe", '-luser32')
# ZipFile includes the hidden .runtime directory; Compress-Archive can omit hidden paths.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $build 'payload.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
[IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
Copy-Item $zip "$dist\NexDrop-Windows-x64-Portable.zip" -Force
$zipResource = $zip.Replace('\', '/')
$scriptResource = "$root\windows\packaging\install.ps1".Replace('\', '/')
[IO.File]::WriteAllText("$build\setup.rc", "101 RCDATA `"$zipResource`"`r`n102 RCDATA `"$scriptResource`"`r`n")
Run "$Mingw\windres.exe" @("$build\setup.rc", '-O', 'coff', '-o', "$build\setup.res")
Run "$Mingw\g++.exe" @('-std=c++17', '-O2', '-static', '-municode', '-mwindows', "$root\windows\packaging\setup.cpp", "$build\setup.res", '-o', "$dist\NexDrop-Setup.exe", '-luser32')
Write-Host "Installer: $dist\NexDrop-Setup.exe"
