param(
    [switch]$SkipPortable
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Dist = Join-Path $Root "dist"
$AppFiles = Join-Path $Dist "app-files"
$ObjDir = Join-Path $Root "obj-build"
$PayloadZip = Join-Path $ObjDir "IbraDropPayload.zip"
$SetupExe = Join-Path $Dist "IbraDrop-Setup.exe"
$PortableDir = Join-Path $Dist "portable"

Write-Host "=== 1. Membersihkan output build sebelumnya ===" -ForegroundColor Cyan
if (Test-Path $AppFiles) { Remove-Item $AppFiles -Recurse -Force }
if (Test-Path $ObjDir) { Remove-Item $ObjDir -Recurse -Force }
New-Item -ItemType Directory -Path $Dist -Force | Out-Null
New-Item -ItemType Directory -Path $AppFiles -Force | Out-Null
New-Item -ItemType Directory -Path $ObjDir -Force | Out-Null

Write-Host "=== 2. Mempublikasikan IbraDrop (Self-Contained Win-x64) ===" -ForegroundColor Cyan
dotnet publish "$Root\src\IbraDrop\IbraDrop.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishReadyToRun=false `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $AppFiles

if ($LASTEXITCODE -ne 0) { throw "dotnet publish gagal." }

# Hapus folder bahasa non-id/en jika ingin lebih ringan (opsional)
Get-ChildItem $AppFiles -Directory | Where-Object {
    $_.Name -match '^[a-z]{2}(-[A-Za-z0-9]+)?$' -and $_.Name -notin @('en', 'id')
} | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

Write-Host "=== 3. Mengemas payload aplikasi ===" -ForegroundColor Cyan
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($AppFiles, $PayloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "=== 4. Mengompilasi Installer IbraDrop-Setup.exe ===" -ForegroundColor Cyan
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $Csc)) { throw "csc.exe tidak ditemukan di $Csc" }

& $Csc /nologo /optimize+ /target:winexe `
    /win32icon:"$Root\src\IbraDrop\Assets\app.ico" `
    /resource:"$PayloadZip,IbraDropPayload.zip" `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /reference:System.IO.Compression.dll `
    /reference:System.IO.Compression.FileSystem.dll `
    /out:"$SetupExe" `
    "$Root\src\IbraDrop.Installer\InstallerProgram.cs"

if ($LASTEXITCODE -ne 0) { throw "Kompilasi installer gagal." }

if (-not $SkipPortable) {
    Write-Host "=== 5. Membuat versi Portable (Single-File .exe) ===" -ForegroundColor Cyan
    if (Test-Path $PortableDir) { Remove-Item $PortableDir -Recurse -Force }
    dotnet publish "$Root\src\IbraDrop\IbraDrop.csproj" `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o $PortableDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish portable gagal." }
}

Remove-Item $ObjDir -Recurse -Force -ErrorAction SilentlyContinue

Write-Host ""
Write-Host "Build selesai!" -ForegroundColor Green
Get-Item $SetupExe | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length/1MB,2)}}
if (-not $SkipPortable -and (Test-Path "$PortableDir\IbraDrop.exe")) {
    Get-Item "$PortableDir\IbraDrop.exe" | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length/1MB,2)}}
}
