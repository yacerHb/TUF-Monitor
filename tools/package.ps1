# Produit dans dist/ : archive portable, installateur et sommes SHA-256. À lancer après la compilation Release.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = ([xml](Get-Content "$root/Directory.Build.props")).Project.PropertyGroup.Version | Select-Object -First 1
$build = "$root/src/TufMonitor.App/bin/Release/net48"
$dist = "$root/dist"
Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$dist/portable/TUF-Monitor" | Out-Null

Copy-Item "$build/TUF-Monitor.exe*" "$dist/portable/TUF-Monitor"
@"
Version portable de TUF Monitor $version.
Ce fichier demande de garder réglages et journaux dans le sous-dossier « data ».
Supprimez-le pour utiliser le dossier habituel de Windows.
"@ | Set-Content "$dist/portable/TUF-Monitor/portable.txt" -Encoding utf8
Compress-Archive "$dist/portable/TUF-Monitor" "$dist/TUF-Monitor-$version-Portable.zip" -CompressionLevel Optimal
Remove-Item "$dist/portable" -Recurse -Force

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    if (-not $env:CI) { throw "Inno Setup 6 est nécessaire : https://jrsoftware.org/isinfo.php" }
    choco install innosetup --no-progress -y | Out-Null
    $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
}
& $iscc /Qp "/DAppVersion=$version" "$root/installer/tuf-monitor.iss"
if ($LASTEXITCODE -ne 0) { throw "Inno Setup a échoué ($LASTEXITCODE)" }

Get-ChildItem $dist -File | ForEach-Object { "$((Get-FileHash $_ -Algorithm SHA256).Hash.ToLower())  $($_.Name)" } | Set-Content "$dist/SHA256SUMS.txt" -Encoding ascii
Get-ChildItem $dist | ForEach-Object { "MESURE  $($_.Name) : $([math]::Round($_.Length / 1KB)) Ko" }
