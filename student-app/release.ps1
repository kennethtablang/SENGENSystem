# Makes a new release of the SEN-GEN student app and puts it in app-releases\.
#
#   .\student-app\release.ps1 -Version 1.0.1 -Notes "Fixed the photo upload", "Faster start"
#   .\student-app\release.ps1 -Version 1.1.0 -Notes "..." -Required     # students must update to continue
#
# Then publish the site as usual (deploy\). Installed apps find the release by themselves.
#
# The signing key is made on the first release and kept OUTSIDE the project, in
# %USERPROFILE%\.sengen\student-app-key. Back that folder up: Android only accepts an update signed
# with the same key, so without it every student would have to uninstall and install again.

param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string[]]$Notes,
    [switch]$Required,
    # The SEN-GEN address the app opens. Leave out to use the one in SENGEN.StudentApp.csproj.
    [string]$ServerUrl,
    [string]$AndroidSdk = 'C:\Program Files (x86)\Android\android-sdk',
    [string]$KeyFolder = (Join-Path $env:USERPROFILE '.sengen\student-app-key'),
    [string]$ReleasesFolder = (Join-Path (Split-Path $PSScriptRoot -Parent) 'app-releases')
)

$ErrorActionPreference = 'Stop'
$utf8 = New-Object System.Text.UTF8Encoding $false
$project = Join-Path $PSScriptRoot 'SENGEN.StudentApp.csproj'
$list = Join-Path $ReleasesFolder 'releases.json'
$certFile = Join-Path $ReleasesFolder 'signing-certificate.txt'
$appId = 'ph.sengen.student'

# --- Tools (installed with Visual Studio's Android workload) ---
$jdk = Get-ChildItem 'C:\Program Files\Android\openjdk' -Directory -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
if (-not $jdk) { throw 'The Android JDK was not found. Install the .NET MAUI / Android workload in the Visual Studio Installer.' }
$buildTools = Get-ChildItem (Join-Path $AndroidSdk 'build-tools') -Directory -ErrorAction SilentlyContinue | Sort-Object { [version]$_.Name } | Select-Object -Last 1
if (-not $buildTools) { throw "Android build tools were not found in $AndroidSdk. Pass the right folder with -AndroidSdk." }
$keytool = Join-Path $jdk.FullName 'bin\keytool.exe'
$env:JAVA_HOME = $jdk.FullName    # apksigner needs it

# --- What has been released so far ---
New-Item -ItemType Directory -Force $ReleasesFolder | Out-Null
$releases = @()
if (Test-Path $list) { $releases = @(([System.IO.File]::ReadAllText($list, $utf8) | ConvertFrom-Json) | ForEach-Object { $_ }) }
$last = $releases | Sort-Object build | Select-Object -Last 1
if ($last -and [version]$Version -le [version]$last.version) { throw "Version $Version is not newer than the last release, $($last.version)." }
$build = if ($last) { [int]$last.build + 1 } else { 1 }
$apkName = "SEN-GEN-Student-$Version.apk"

if (-not $ServerUrl) { $ServerUrl = (& dotnet msbuild $project -getProperty:ServerUrl).Trim() }
if ($ServerUrl -notmatch '^https://[^/\s]+$') { throw "The app's server address must look like https://sengen.example.edu.ph, without a path. It is '$ServerUrl'." }

# --- The signing key ---
$keystore = Join-Path $KeyFolder 'student-app.keystore'
$passwordFile = Join-Path $KeyFolder 'password.txt'
if (-not (Test-Path $keystore) -or -not (Test-Path $passwordFile)) {
    if ($last) {
        throw "The signing key is missing from $KeyFolder. Restore your backup of that folder. Do not make a new key: installed apps would refuse every update."
    }
    if (Test-Path $keystore) { throw "password.txt is missing from $KeyFolder. Restore it, or move the unused student-app.keystore away." }
    New-Item -ItemType Directory -Force $KeyFolder | Out-Null
    $bytes = New-Object byte[] 24
    $random = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $random.GetBytes($bytes)
    $random.Dispose()
    [System.IO.File]::WriteAllText($passwordFile, ([Convert]::ToBase64String($bytes) -replace '[^A-Za-z0-9]', 'x'), $utf8)
    # keytool writes its progress to the error stream, which PowerShell would treat as a failure.
    $make = Start-Process $keytool -NoNewWindow -Wait -PassThru -ArgumentList @('-genkeypair', '-keystore', "`"$keystore`"", '-storetype', 'PKCS12',
        '-storepass:file', "`"$passwordFile`"", '-alias', 'sengen', '-keyalg', 'RSA', '-keysize', '4096', '-validity', '18250', '-dname', '"CN=SEN-GEN Student App"')
    if ($make.ExitCode -ne 0) { throw 'The signing key could not be made.' }
    Write-Host "Made the app's signing key in $KeyFolder. Back that folder up." -ForegroundColor Yellow
}

# --- Build and sign (from nothing each time: leftovers of a failed build can skip the signing) ---
$out = Join-Path ([System.IO.Path]::GetTempPath()) "sengen-student-app-$build"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
Write-Host "Building version $Version (build $build) for $ServerUrl ..."
# The signing tool reads the password from this variable, so it never appears in the build's output.
$env:SENGEN_APP_KEY_PASSWORD = [System.IO.File]::ReadAllText($passwordFile, $utf8).Trim()
& dotnet publish $project -c Release --artifacts-path "$out\build" -o "$out\apk" "-p:ApplicationDisplayVersion=$Version" "-p:ApplicationVersion=$build" "-p:ServerUrl=$ServerUrl" `
    "-p:AndroidSdkDirectory=$AndroidSdk" "-p:JavaSdkDirectory=$($jdk.FullName)" `
    -p:AndroidKeyStore=true "-p:AndroidSigningKeyStore=$keystore" -p:AndroidSigningKeyAlias=sengen `
    -p:AndroidSigningStorePass=env:SENGEN_APP_KEY_PASSWORD -p:AndroidSigningKeyPass=env:SENGEN_APP_KEY_PASSWORD --nologo -v:minimal
$buildResult = $LASTEXITCODE
Remove-Item Env:SENGEN_APP_KEY_PASSWORD
if ($buildResult -ne 0) { throw 'The app did not build.' }
$apk = Join-Path $out "apk\$appId-Signed.apk"
if (-not (Test-Path $apk)) { throw "The build finished but $apk is missing." }

# --- Check the result before anyone can download it ---
$badging = (& (Join-Path $buildTools.FullName 'aapt2.exe') dump badging $apk) -join "`n"
if ($badging -notmatch "package: name='$([regex]::Escape($appId))' versionCode='$build' versionName='$([regex]::Escape($Version))'") { throw 'The APK does not carry the expected name and version.' }
$signature = (& (Join-Path $buildTools.FullName 'apksigner.bat') verify --print-certs $apk) -join "`n"
if ($LASTEXITCODE -ne 0 -or $signature -notmatch 'certificate SHA-256 digest: ([0-9a-f]{64})') { throw 'The APK is not signed correctly.' }
$certificate = $Matches[1]
if (Test-Path $certFile) {
    if ([System.IO.File]::ReadAllText($certFile, $utf8).Trim() -ne $certificate) { throw 'This APK is signed with a different key from the earlier releases. Phones would refuse it. Restore the original key folder.' }
} else {
    [System.IO.File]::WriteAllText($certFile, "$certificate`n", $utf8)
}

# --- Put it in the folder, then list it (in that order, so the list never names a missing file) ---
$target = Join-Path $ReleasesFolder $apkName
Copy-Item $apk $target -Force
$entry = [ordered]@{
    version    = $Version
    build      = $build
    file       = $apkName
    sha256     = (Get-FileHash $target -Algorithm SHA256).Hash.ToLowerInvariant()
    size       = (Get-Item $target).Length
    releasedOn = (Get-Date -Format 'yyyy-MM-dd')
    required   = [bool]$Required
    notes      = @($Notes)
}
$all = @([pscustomobject]$entry) + @($releases | Sort-Object build -Descending)
[System.IO.File]::WriteAllText($list, (ConvertTo-Json -InputObject $all -Depth 5) + "`n", $utf8)
Remove-Item $out -Recurse -Force

Write-Host ''
Write-Host ("Done: {0} ({1:N1} MB)" -f $target, ((Get-Item $target).Length / 1MB)) -ForegroundColor Green
Write-Host 'Publish the site (deploy\) to offer it to students.'
