# Builds the two test executables with the in-box .NET Framework compiler.
# Usage: powershell -ExecutionPolicy Bypass -File tools\build-tests.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "The .NET Framework C# compiler was not found." }
$out = Join-Path $root "dist\tests"
New-Item -ItemType Directory -Force -Path $out | Out-Null
$refs = @("System.dll","System.Core.dll","System.Drawing.dll","System.Windows.Forms.dll","System.Management.dll","System.Xml.dll","System.Web.Extensions.dll") | ForEach-Object { "/r:$_" }
$src = Get-ChildItem (Join-Path $root "src") -Recurse -Filter *.cs | ForEach-Object { $_.FullName }
function Build-Test([string]$main, [string]$source, [string]$name) {
  $cscArgs = @("/nologo","/target:exe","/platform:anycpu","/codepage:65001","/main:$main","/out:$out\$name.exe") + $refs + $src + @((Join-Path $root $source))
  & $csc $cscArgs
  if ($LASTEXITCODE -ne 0) { throw "Compiling $name failed." }
  Write-Host "[OK] $out\$name.exe"
}
Build-Test "MineManager.Smoke" "tests\Smoke.cs" "Smoke"
Build-Test "MineManager.RecoveryReportTest" "tests\RecoveryReportTest.cs" "RecoveryReportTest"
Build-Test "MineManager.PathSafetyTest" "tests\PathSafetyTest.cs" "PathSafetyTest"
Build-Test "MineManager.StartupTest" "tests\StartupTest.cs" "StartupTest"
Build-Test "MineManager.DiskAnalyzerTest" "tests\DiskAnalyzerTest.cs" "DiskAnalyzerTest"
Build-Test "MineManager.ServicesTest" "tests\ServicesTest.cs" "ServicesTest"
Build-Test "MineManager.LangOverrideTest" "tests\LangOverrideTest.cs" "LangOverrideTest"
Build-Test "MineManager.BootTrustTest" "tests\BootTrustTest.cs" "BootTrustTest"
Build-Test "MineManager.SleepWakeTest" "tests\SleepWakeTest.cs" "SleepWakeTest"
Build-Test "MineManager.ShellExtTest" "tests\ShellExtTest.cs" "ShellExtTest"
Build-Test "MineManager.BrowserAuditTest" "tests\BrowserAuditTest.cs" "BrowserAuditTest"
Build-Test "MineManager.NetAuditTest" "tests\NetAuditTest.cs" "NetAuditTest"
Build-Test "MineManager.TrustAuditTest" "tests\TrustAuditTest.cs" "TrustAuditTest"