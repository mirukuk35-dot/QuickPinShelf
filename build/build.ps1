# QuickPinShelf build script (.NET Framework 4.x / csc, 外部依存なし)
#   .\build.ps1                 … アイコン生成 → 本体ビルド（dist\QuickPinShelf.exe）
#   .\build.ps1 -Test           … 上記に加えてロジックの自己テストを実行
#   .\build.ps1 -OutDir <dir>   … ビルド後に exe を <dir> へもコピー
# 毎回同じ場所へコピーしたい場合は build\build.local.ps1（Git 管理外）に  $OutDir = "D:\path"  と書く。
param([switch]$Test, [string]$OutDir)
$ErrorActionPreference = "Stop"
$csc   = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf   = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$build = $PSScriptRoot
$root  = Split-Path $build -Parent
$src   = Join-Path $root "src"
$dist  = Join-Path $root "dist"
$local = Join-Path $build "build.local.ps1"
if (-not $OutDir -and (Test-Path $local)) { . $local }
foreach ($d in @($dist, $OutDir)) { if ($d -and -not (Test-Path $d)) { New-Item -ItemType Directory -Path $d | Out-Null } }
$refs = @("/reference:System.dll","/reference:System.Drawing.dll","/reference:System.Windows.Forms.dll","/reference:System.Web.Extensions.dll",
  "/reference:$wpf\UIAutomationClient.dll","/reference:$wpf\UIAutomationTypes.dll")

function Invoke-Csc([string[]]$a) {
  & $csc $a | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "csc failed ($LASTEXITCODE)" }
}

Write-Host "[1/4] Generating icon..." -ForegroundColor Cyan
Invoke-Csc @("/nologo","/target:exe","/out:$build\MakeIco.exe","/reference:System.Drawing.dll","$build\MakeIco.cs")
Push-Location $build; & "$build\MakeIco.exe"; Pop-Location

Write-Host "[2/4] Compiling app..." -ForegroundColor Cyan
$sources = Get-ChildItem -Path $src -Filter *.cs | ForEach-Object { $_.FullName }
Invoke-Csc (@("/nologo","/target:winexe","/platform:anycpu","/optimize+","/warnaserror+",
  "/out:$dist\QuickPinShelf.exe","/win32icon:$build\icon.ico","/win32manifest:$src\app.manifest") + $refs + $sources)

if ($Test) {
  Write-Host "[3/4] Self test..." -ForegroundColor Cyan
  $logic = @("$src\Store.cs","$src\Config.cs","$src\I18n.cs","$root\tests\SelfTest.cs")
  Invoke-Csc (@("/nologo","/target:exe","/out:$build\SelfTest.exe") + $refs + $logic)
  & "$build\SelfTest.exe"
  if ($LASTEXITCODE -ne 0) { throw "Self test failed" }
} else { Write-Host "[3/4] Self test skipped (-Test で実行)" -ForegroundColor DarkGray }

if ($OutDir) {
  Write-Host "[4/4] Copy to $OutDir ..." -ForegroundColor Cyan
  Copy-Item "$dist\QuickPinShelf.exe" (Join-Path $OutDir "QuickPinShelf.exe") -Force
  Get-Item (Join-Path $OutDir "QuickPinShelf.exe") | Select-Object FullName, Length, LastWriteTime
} else {
  Write-Host "[4/4] Copy skipped (-OutDir 未指定)" -ForegroundColor DarkGray
  Get-Item "$dist\QuickPinShelf.exe" | Select-Object FullName, Length, LastWriteTime
}
