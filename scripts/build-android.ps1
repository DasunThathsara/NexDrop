param([string]$Sdk = "$env:LOCALAPPDATA\Android\Sdk", [string]$Java = $env:JAVA_HOME)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Java) { $Java = Split-Path (Split-Path (Get-Command javac.exe).Source -Parent) -Parent }
$env:JAVA_HOME = $Java
$tools = (Get-ChildItem (Join-Path $Sdk 'build-tools') -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$platform = (Get-ChildItem (Join-Path $Sdk 'platforms') -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$androidJar = Join-Path $platform 'android.jar'
$build = Join-Path $root 'build\android'
$dist = Join-Path $root 'dist'
$signing = Join-Path $root 'build\signing'
New-Item -ItemType Directory -Force $build, $dist, $signing, "$build\classes", "$build\dex" | Out-Null
function Run([string]$Exe, [string[]]$Arguments) { & $Exe @Arguments; if ($LASTEXITCODE -ne 0) { throw "$Exe failed ($LASTEXITCODE)" } }
$bc = "$root\vendor\android\bcprov-jdk18on-1.83.jar"
Run "$Java\bin\javac.exe" @('--release', '8', '-encoding', 'UTF-8', '-classpath', "$androidJar;$bc", '-d', "$build\classes", "$root\android\src\com\nexdrop\app\TransferEngine.java", "$root\android\src\com\nexdrop\app\MainActivity.java", "$root\android\src\com\nexdrop\app\PairingPin.java", "$root\android\src\com\nexdrop\app\PinPairing.java")
Run "$Java\bin\jar.exe" @('cf', "$build\classes.jar", '-C', "$build\classes", '.')
Run 'python' @("$root\scripts\prepare-android-library.py")
Run "$Java\bin\java.exe" @('-cp', "$tools\lib\d8.jar", 'com.android.tools.r8.R8', '--release', '--min-api', '26', '--lib', $androidJar, '--pg-conf', "$root\android\r8-rules.pro", '--output', "$build\dex", "$build\classes.jar", "$build\bcprov-android.jar")
New-Item -ItemType Directory -Force "$root\android\assets" | Out-Null
Copy-Item "$root\vendor\LICENSE-BouncyCastle.md" "$root\android\assets\LICENSE-BouncyCastle.md" -Force
Run "$tools\aapt.exe" @('package', '-f', '-M', "$root\android\AndroidManifest.xml", '-A', "$root\android\assets", '-I', $androidJar, '-F', "$build\unsigned.apk")
Push-Location "$build\dex"
try { $dexFiles = @(Get-ChildItem -Filter 'classes*.dex' | Select-Object -ExpandProperty Name); Run "$tools\aapt.exe" (@('add', "$build\unsigned.apk") + $dexFiles) } finally { Pop-Location }
Run "$tools\zipalign.exe" @('-f', '4', "$build\unsigned.apk", "$build\aligned.apk")
$keystore = Join-Path $signing 'nexdrop-release.p12'
$password = Join-Path $signing 'keystore-password.txt'
if (!(Test-Path $keystore)) {
    $random = New-Object byte[] 32
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($random)
    [IO.File]::WriteAllText($password, [Convert]::ToBase64String($random))
    Run "$Java\bin\keytool.exe" @('-genkeypair', '-keystore', $keystore, '-storetype', 'PKCS12', '-storepass:file', $password, '-alias', 'nexdrop', '-keyalg', 'RSA', '-keysize', '3072', '-validity', '10000', '-dname', 'CN=NexDrop Release, O=NexDrop')
}
Run "$tools\apksigner.bat" @('sign', '--ks', $keystore, '--ks-key-alias', 'nexdrop', '--ks-pass', "file:$password", '--out', "$dist\NexDrop-1.2.0.apk", "$build\aligned.apk")
Run "$tools\apksigner.bat" @('verify', '--verbose', "$dist\NexDrop-1.2.0.apk")
Write-Host "APK: $dist\NexDrop-1.2.0.apk"
Write-Host 'Back up build\signing privately. Future APK updates must use this same signing key.'
