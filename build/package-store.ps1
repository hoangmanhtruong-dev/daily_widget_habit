param(
    [string]$Configuration = "Release",
    [string]$Version = "6.0.1.0",
    [string]$OutputDirectory
)

# Đóng gói app WinUI thành MSIX để tải lên Partner Center. Gói chưa ký: Store ký khi phát hành.
# Chạy: pwsh build/package-store.ps1   (cần Windows SDK có makeappx.exe)
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root "src\HabitGrid.WinUI\HabitGrid.WinUI.csproj"
$widgetsProj = Join-Path $root "src\HabitGrid.WidgetHost\HabitGrid.WidgetHost.csproj"
$pkgDir = Join-Path $root "src\HabitGrid.Package"
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $root "artifacts\store" }
$layout = Join-Path $out "layout"
$msix = Join-Path $out "HabitGrid_${Version}_x64.msix"

if (Test-Path -LiteralPath $layout) {
    $resolvedLayout = (Resolve-Path -LiteralPath $layout).ProviderPath
    if ((Split-Path -Parent $resolvedLayout) -ne (Resolve-Path -LiteralPath $out).ProviderPath -or
        (Get-Item -LiteralPath $layout).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw "Thư mục layout không hợp lệ: $resolvedLayout"
    }
    Remove-Item -LiteralPath $resolvedLayout -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $layout | Out-Null

Write-Host "[1/4] Publish HabitGrid.WinUI (self-contained, win-x64, ReadyToRun)" -ForegroundColor Yellow
dotnet publish $proj -c $Configuration -r win-x64 --self-contained true -p:Platform=x64 -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o $layout
if ($LASTEXITCODE -ne 0) { throw "dotnet publish thất bại" }

# WidgetHost cùng thư mục: hai exe dùng chung runtime .NET và các thư viện HabitGrid.* (cùng phiên bản nên ghi đè an toàn).
Write-Host "[1b/4] Publish HabitGrid.WidgetHost vào cùng layout (ReadyToRun)" -ForegroundColor Yellow
dotnet publish $widgetsProj -c $Configuration -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -p:DebugSymbols=false -o $layout
if ($LASTEXITCODE -ne 0) { throw "dotnet publish WidgetHost thất bại" }
foreach ($exe in "HabitGrid.WinUI.exe", "HabitGrid.WidgetHost.exe") {
    if (-not (Test-Path (Join-Path $layout $exe))) { throw "Thiếu $exe trong layout" }
}

Write-Host "[2/4] Manifest + logo + resources.pri" -ForegroundColor Yellow
$manifest = (Get-Content (Join-Path $pkgDir "AppxManifest.WinUI.xml") -Raw) -replace 'Version="1\.0\.0\.0"', "Version=`"$Version`""
Set-Content -Path (Join-Path $layout "AppxManifest.xml") -Value $manifest -Encoding utf8
$images = Join-Path $layout "Images"
New-Item -ItemType Directory -Force -Path $images | Out-Null
Get-ChildItem (Join-Path $pkgDir "Images") -Filter *.png | Where-Object { $_.Name -notlike "StoreListing-*" } | Copy-Item -Destination $images

$sdkBin = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Filter makeappx.exe -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match "\\x64\\" } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty DirectoryName
if (-not $sdkBin) { throw "Không thấy Windows SDK x64 bin (cài Windows SDK)." }
$makeappx = Join-Path $sdkBin "makeappx.exe"
$makepri = Join-Path $sdkBin "makepri.exe"
if (-not (Test-Path $makepri)) { throw "Không thấy makepri.exe tại $sdkBin" }

$priStage = Join-Path $out "_pri_stage"
if (Test-Path -LiteralPath $priStage) { Remove-Item -LiteralPath $priStage -Recurse -Force }
$priImages = Join-Path $priStage "Images"
New-Item -ItemType Directory -Force -Path $priImages | Out-Null
Copy-Item -Path (Join-Path $images "*.png") -Destination $priImages
Copy-Item -Path (Join-Path $layout "HabitGrid.WinUI.pri") -Destination $priStage
Copy-Item -Path (Join-Path $layout "Microsoft.UI*.pri") -Destination $priStage
Copy-Item -Path (Join-Path $layout "Microsoft.Windows*.pri") -Destination $priStage

$priConfig = Join-Path $out "_priconfig.xml"
& $makepri createconfig /cf $priConfig /dq en-US /pv 10.0.0 /o
if ($LASTEXITCODE -ne 0) { throw "makepri createconfig thất bại" }
# Gộp toàn bộ vào 1 file resources.pri duy nhất (tránh tách scale-.pri trong single MSIX)
$cfgXml = [System.IO.File]::ReadAllText($priConfig)
$cfgXml = [System.Text.RegularExpressions.Regex]::Replace($cfgXml, '(?s)\s*<packaging>.*?</packaging>', '')
[System.IO.File]::WriteAllText($priConfig, $cfgXml, [System.Text.UTF8Encoding]::new($false))

& $makepri new /pr $priStage /cf $priConfig /mn (Join-Path $layout "AppxManifest.xml") /of (Join-Path $layout "resources.pri") /o
if ($LASTEXITCODE -ne 0) { throw "makepri new thất bại" }
Remove-Item -LiteralPath $priStage -Recurse -Force
Remove-Item -LiteralPath $priConfig -Force

Write-Host "[3/4] makeappx" -ForegroundColor Yellow
& $makeappx pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "makeappx thất bại" }

Write-Host "[4/4] Xong" -ForegroundColor Green
Get-Item $msix | Select-Object FullName, @{n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } }
