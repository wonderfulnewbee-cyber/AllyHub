param(
    [Parameter(Mandatory=$true)] [string] $OutputDirectory
)
$ErrorActionPreference = 'Stop'
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[void][IO.Directory]::CreateDirectory($destination)
$testExe = Join-Path ([IO.Path]::GetTempPath()) ("AllyHub.UiSmoke-" + [Guid]::NewGuid().ToString("N") + ".exe")
$fixtureExe = [IO.Path]::ChangeExtension($testExe, ".fixture.exe")
$source = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $source
try {
    $runtime = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $options = @('/nologo', '/langversion:5', '/platform:x64', '/codepage:65001', '/utf8output',
        '/target:exe', '/main:AllyHub.UiSmoke', '/define:ALLYHUB_UI_SMOKE', "/out:$testExe",
        "/lib:$runtime\WPF", '/r:WindowsBase.dll', '/r:PresentationFramework.dll',
        '/r:PresentationCore.dll', '/r:System.Xaml.dll', '/r:System.Security.dll', '/r:System.Xml.dll',
        '/r:System.Runtime.Serialization.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
        '/resource:assets\PIA08329.jpg,AllyHub.PIA08329.jpg')
    $files = @(Get-ChildItem -LiteralPath $source -Filter '*.cs' -File |
               Sort-Object Name | ForEach-Object { $_.FullName })
    $files += Join-Path $PSScriptRoot 'UiSmoke.cs'
    $files += Join-Path $PSScriptRoot 'UiGlassChecks.cs'
    $files += Join-Path $PSScriptRoot 'UiCollectionChecks.cs'
    & (Join-Path $runtime 'csc.exe') /nologo /target:winexe /define:ALLYHUB_PROCESS_FIXTURE "/out:$fixtureExe" (Join-Path $PSScriptRoot 'UiSmoke.cs')
    if ($LASTEXITCODE -ne 0) { throw "Windowless fixture build failed ($LASTEXITCODE)." }
    & (Join-Path $runtime 'csc.exe') @options @files
    if ($LASTEXITCODE -ne 0) { throw "UI smoke build failed ($LASTEXITCODE)." }
    & $testExe $destination $fixtureExe
    if ($LASTEXITCODE -ne 0) { throw "UI smoke checks failed ($LASTEXITCODE)." }
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $testExe) { Remove-Item -LiteralPath $testExe -Force }
    if (Test-Path -LiteralPath $fixtureExe) { Remove-Item -LiteralPath $fixtureExe -Force }
}
