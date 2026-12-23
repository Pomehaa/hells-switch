param([switch]$Tests,[switch]$DirectoryChecks,[switch]$DashboardChecks,[switch]$RebuildIcon,[switch]$LanguageChecks,[switch]$SwitchChecks,[switch]$FlowChecks,[switch]$CharacterChecks,[switch]$HealthChecks,[string]$OutputDirectory)
# Build from the bundled data with the local Windows .NET Framework compiler.
$ErrorActionPreference = 'Stop'
if (!$OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot 'dist' }
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$includeMotion = -not ($Tests -or $DirectoryChecks -or $DashboardChecks -or $LanguageChecks -or $SwitchChecks -or $FlowChecks -or $HealthChecks)
$obj = Join-Path $PSScriptRoot 'obj'
foreach ($dir in @($obj,(Join-Path $obj 'CharacterAssets'))) {
    if ((Test-Path -LiteralPath $dir) -and ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Expected a local build directory.'
    }
}
& (Join-Path $PSScriptRoot 'assets\prepare.ps1') -Destination $obj -WithMotion:$includeMotion
Push-Location -LiteralPath $obj
try {
$manifestVersion = ([xml](Get-Content -LiteralPath 'app.manifest' -Raw)).assembly.assemblyIdentity.version
$assemblyVersion = [regex]::Match((Get-Content -LiteralPath 'Ui.cs' -Encoding UTF8 -Raw), 'AssemblyVersion\("([0-9.]+)"\)').Groups[1].Value
if (-not $assemblyVersion -or $assemblyVersion -ne $manifestVersion) { throw 'Ui.cs and app.manifest must specify the same version.' }
$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$flags = @('/utf8output','/nologo','/noconfig','/platform:x64','/optimize+','/warn:4','/codepage:65001','/langversion:5','/win32manifest:app.manifest')
foreach ($ref in 'System','System.Core','System.Windows.Forms','System.Drawing','System.Security','System.Web.Extensions','System.Xml','System.Xaml','System.Configuration','WPF\PresentationFramework','WPF\WindowsBase','WPF\PresentationCore') {
    $flags += '/reference:' + (Join-Path $framework ($ref + '.dll'))
}
$flags+='/resource:BrandReference.png,Hells.Brand'
$flags+='/resource:BrandLight.png,Hells.Brand.Light'
$flags+='/resource:banner.html,Hells.Banner.Ru'
$flags+='/resource:banner-en.html,Hells.Banner.En'
foreach ($plate in 'Borough','Ramparts','Firmament','inferno','heaven','HellFloor','AngelFloor') {
    $flags += "/resource:CharacterAssets\$plate.png,Hells.Scene.$plate"
}
foreach ($branch in 'hell','angel') {
    foreach ($index in 1..10) {
        $number = $index.ToString('00')
        $name = $branch + $number
        $flags += "/resource:CharacterAssets\$name.png,Hells.Character.$name"
        if ($includeMotion) {
            if ($index -eq 1) {
                $welcomeSheet = "CharacterAssets\welcome.$name-idle.webp"
                if (-not (Test-Path -LiteralPath $welcomeSheet -PathType Leaf)) { throw "Missing welcome animation $welcomeSheet" }
                $flags += "/resource:$welcomeSheet,Hells.Motion.welcome.$name"
            }
            $sheet = if ($index -le 3) { "CharacterAssets\$name-atlas.png" } else { "CharacterAssets\$name-idle.webp" }
            if (-not (Test-Path -LiteralPath $sheet -PathType Leaf)) { throw "Missing character animation $sheet" }
            $flags += "/resource:$sheet,Hells.Motion.$name"
        }
    }
}
if ($RebuildIcon) {
    $builder = Join-Path $env:TEMP ('Orbit.Icon.'+[guid]::NewGuid().ToString('N')+'.exe')
    try {
        & $compiler $flags /target:exe /main:Orbit.LauncherIcon ("/out:"+$builder) LauncherIcon.cs
        if ($LASTEXITCODE -ne 0) {throw 'Icon builder compilation failed'}
        & $builder
        if ($LASTEXITCODE -ne 0) {throw 'Icon generation failed'}
    } finally {
        if (Test-Path -LiteralPath $builder) {Remove-Item -LiteralPath $builder}
    }
}
$files = @('Lang.cs','Core.cs','Windows.cs','Server.cs','Ui.cs','Pages.cs','Integration.cs','DirectoryView.cs','Brand.cs','HellsTheme.cs','ThemeModes.cs','SingleInstance.cs','Dashboard.cs','DashboardControls.cs','UsageUpdates.cs')
$files += @('DesktopExit.cs','ShopBanner.cs','CharacterProgress.cs','CharacterArt.cs','CharacterPage.cs','CityScene.cs','Health.cs','CodexSignals.cs','HealthView.cs')
$files += @('EvolutionArt.cs','EvolutionTheme.cs','EvolutionPage.cs','Welcome.cs')
if ($HealthChecks) {
    $flags += @('/define:HEALTH_CHECKS;TEST','/target:exe','/main:Orbit.HealthChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.HealthChecks.exe')))
    $files += @('HealthChecks.cs','Tests.cs')
} elseif ($CharacterChecks) {
    $flags += @('/define:CHARACTER_CHECKS','/target:exe','/main:Orbit.CharacterChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.CharacterChecks.exe')))
    $files += @('CharacterChecks.cs','CharacterReel.cs','EvolutionChecks.cs')
} elseif ($FlowChecks) {
    $flags += @('/define:FLOW_CHECKS','/target:exe','/main:Orbit.FlowChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.FlowChecks.exe')))
    $files += 'FlowChecks.cs'
} elseif ($SwitchChecks) {
    & $compiler $flags /define:TRAY_FIXTURE /target:winexe /main:Orbit.SwitchChecks ("/out:"+(Join-Path $env:TEMP 'Orbit.TrayFixture.exe')) SwitchChecks.cs
    if ($LASTEXITCODE -ne 0) {throw 'Tray fixture build failed'}
    $flags += @('/define:SWITCH_CHECKS;TEST','/target:exe','/main:Orbit.SwitchChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.SwitchChecks.exe')))
    $files += @('SwitchChecks.cs','Tests.cs')
} elseif ($LanguageChecks) {
    $flags += @('/define:LANGUAGE_CHECKS','/target:exe','/main:Orbit.LanguageChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.LanguageChecks.exe')))
    $files += 'LanguageChecks.cs'
} elseif ($DashboardChecks) {
    $flags += @('/define:DASHBOARD_CHECKS','/target:exe','/main:Orbit.DashboardChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.DashboardChecks.exe')))
    $files += @('DashboardChecks.cs','AuditChecks.cs')
} elseif ($DirectoryChecks) {
    $flags += @('/define:DIRECTORY_CHECKS','/target:exe','/main:Orbit.DirectoryChecks',('/out:'+(Join-Path $env:TEMP 'Orbit.DirectoryChecks.exe')))
    $files += 'DirectoryChecks.cs'
} elseif ($Tests) {
    $flags += @('/define:TEST;UI','/target:exe','/main:Orbit.Tests',('/out:'+(Join-Path $env:TEMP 'Orbit.Tests.exe')))
    $files += 'Tests.cs'
} else {
    $target = Join-Path $OutputDirectory 'HellsSwitch.exe'
    $flags += @('/target:winexe','/main:Orbit.Start',('/out:'+$target))
    if (Test-Path -LiteralPath 'Orbit.ico') { $flags += '/win32icon:Orbit.ico' }
}
& $compiler $flags $files
if ($LASTEXITCODE -ne 0) {throw 'Compilation failed'}
if ($target) { Write-Output $target }
} finally {
    Pop-Location
}
