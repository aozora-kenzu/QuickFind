# Skrip PowerShell untuk membangun satu file .exe portable (Self-Contained Single-File)
$ErrorActionPreference = "Stop"

$RootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$AppProject = Join-Path $RootDir "src\QuickFind.App\QuickFind.App.csproj"
$DistDir = Join-Path $RootDir "dist"

Write-Host "Cleaning previous build output..." -ForegroundColor Cyan
if (Test-Path $DistDir) {
    Remove-Item -Path $DistDir -Recurse -Force
}
New-Item -ItemType Directory -Path $DistDir | Out-Null

Write-Host "Publishing portable single-file executable (win-x64)..." -ForegroundColor Cyan
dotnet publish $AppProject `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $DistDir

if ($LASTEXITCODE -ne 0) {
    Write-Error "Publish failed with exit code $LASTEXITCODE."
    exit $LASTEXITCODE
}

# Bersihkan file sisa non-exe jika ada (mis. pdb) agar direktori dist tetap bersih
Get-ChildItem -Path $DistDir -Filter "*.pdb" | Remove-Item -Force -ErrorAction SilentlyContinue

$ExePath = Join-Path $DistDir "QuickFind.App.exe"
$FinalExe = Join-Path $DistDir "QuickFind.exe"
if (Test-Path $ExePath) {
    Move-Item -Path $ExePath -Destination $FinalExe -Force
}

if (-not (Test-Path $FinalExe)) {
    Write-Error "Expected portable executable was not produced at $FinalExe"
    exit 1
}

$SizeMb = [math]::Round((Get-Item $FinalExe).Length / 1MB, 2)
Write-Host "Portable build succeeded!" -ForegroundColor Green
Write-Host "Output: $FinalExe ($SizeMb MB)" -ForegroundColor Green
