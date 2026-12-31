param([string]$Sdk = "$env:LOCALAPPDATA\Android\Sdk", [string]$Java = $env:JAVA_HOME)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Java) { $Java = Split-Path (Split-Path (Get-Command javac.exe).Source -Parent) -Parent }
$env:JAVA_HOME = $Java
$tools = (Get-ChildItem "$Sdk\build-tools" -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$platform = (Get-ChildItem "$Sdk\platforms" -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$build = "$root\build\android-tests"
New-Item -ItemType Directory -Force "$build\classes", "$build\dex" | Out-Null
function Run([string]$Exe, [string[]]$Arguments) { & $Exe @Arguments; if ($LASTEXITCODE -ne 0) { throw "$Exe failed" } }
Run "$Java\bin\javac.exe" @('--release', '8', '-classpath', "$platform\android.jar;$root\build\android\classes.jar", '-d', "$build\classes", "$root\tests\android\InteropTest.java")
Run "$Java\bin\jar.exe" @('cf', "$build\classes.jar", '-C', "$build\classes", '.')
Run "$tools\d8.bat" @('--release', '--min-api', '26', '--lib', "$platform\android.jar", '--classpath', "$root\build\android\classes.jar", '--output', "$build\dex", "$build\classes.jar")
Run "$tools\aapt.exe" @('package', '-f', '-M', "$root\tests\android\AndroidManifest.xml", '-I', "$platform\android.jar", '-F', "$build\unsigned.apk")
Push-Location "$build\dex"
try { Run "$tools\aapt.exe" @('add', "$build\unsigned.apk", 'classes.dex') } finally { Pop-Location }
Run "$tools\zipalign.exe" @('-f', '4', "$build\unsigned.apk", "$build\aligned.apk")
Run "$tools\apksigner.bat" @('sign', '--ks', "$root\build\signing\nexdrop-release.p12", '--ks-key-alias', 'nexdrop', '--ks-pass', "file:$root\build\signing\keystore-password.txt", '--out', "$build\tests.apk", "$build\aligned.apk")
