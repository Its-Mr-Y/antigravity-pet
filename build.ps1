$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root "src"
$assets = Join-Path $root "assets"

Write-Host "Building pet-hook.exe..."
& $csc /nologo /optimize+ /target:exe `
    /r:System.Web.Extensions.dll `
    /out:"$root\pet-hook.exe" `
    "$src\PetHook.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to build pet-hook.exe" }

$hookDir = Join-Path $env:USERPROFILE ".gemini\antigravity-pet"
New-Item -ItemType Directory -Force -Path $hookDir | Out-Null
$destHook = Join-Path $hookDir "pet-hook.exe"
try {
    Copy-Item "$root\pet-hook.exe" $destHook -Force -ErrorAction Stop
} catch {
    if (-not (Test-Path $destHook)) { throw }
    Write-Host "Notice: pet-hook.exe is currently in use by an active hook; keeping installed copy."
}

Write-Host "Building AntigravityPet.exe with embedded anime sprites..."
& $csc /nologo /optimize+ /target:winexe `
    /r:"$wpf\PresentationCore.dll" `
    /r:"$wpf\PresentationFramework.dll" `
    /r:"$wpf\WindowsBase.dll" `
    /r:System.Xaml.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Web.Extensions.dll `
    /resource:"$assets\cat_idle.png,cat_idle.png" `
    /resource:"$assets\cat_work.png,cat_work.png" `
    /resource:"$assets\cat_happy.png,cat_happy.png" `
    /resource:"$assets\cat_sleep.png,cat_sleep.png" `
    /out:"$root\AntigravityPet.exe" `
    "$src\AnimeCatView.cs" `
    "$src\UsageService.cs" `
    "$src\AgentStateWatcher.cs" `
    "$src\PetSettings.cs" `
    "$src\PetWindow.cs" `
    "$src\Program.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to build AntigravityPet.exe" }

Write-Host "Build succeeded: $root\AntigravityPet.exe"
