# Builds Dota2SettingsTransfer.exe with the C# compiler that ships with Windows.
# -Test also builds and runs the tests.
param([switch]$Test)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$common = @('/nologo', '/codepage:65001', '/warn:4', '/warnaserror+', '/optimize+')
$core = Join-Path $PSScriptRoot 'src\Core\*.cs'

if ($Test) {
    $testDir = Join-Path $env:TEMP 'dota2-settings-transfer-tests'
    New-Item -ItemType Directory -Force $testDir | Out-Null
    $testExe = Join-Path $testDir 'Tests.exe'
    & $csc @common '/target:exe' "/out:$testExe" $core (Join-Path $PSScriptRoot 'tests\*.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Tests did not compile' }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
}

if (Test-Path (Join-Path $PSScriptRoot 'src\Ui')) {
    $exe = Join-Path $PSScriptRoot 'Dota2SettingsTransfer.exe'
    & $csc @common '/target:winexe' '/platform:anycpu' "/out:$exe" `
        "/win32icon:$(Join-Path $PSScriptRoot 'src\app.ico')" `
        "/win32manifest:$(Join-Path $PSScriptRoot 'src\app.manifest')" `
        "/resource:$(Join-Path $PSScriptRoot 'src\Ui\MainWindow.xaml'),MainWindow.xaml" `
        "/resource:$(Join-Path $PSScriptRoot 'src\Ui\BackupsWindow.xaml'),BackupsWindow.xaml" `
        "/resource:$(Join-Path $PSScriptRoot 'src\Ui\Theme.xaml'),Theme.xaml" `
        "/reference:$wpf\PresentationFramework.dll" "/reference:$wpf\PresentationCore.dll" `
        "/reference:$wpf\WindowsBase.dll" "/reference:$framework\System.Xaml.dll" `
        '/reference:System.Windows.Forms.dll' `
        $core (Join-Path $PSScriptRoot 'src\Ui\*.cs')
    if ($LASTEXITCODE -ne 0) { throw 'App did not compile' }
    Write-Output "Built $exe"
}
