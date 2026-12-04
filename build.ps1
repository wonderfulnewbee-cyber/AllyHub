# Requires Windows PowerShell 5.1 and .NET Framework 4.8 on 64-bit Windows.
param(
    [switch] $Test,
    [string] $Out
)

$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $runtime = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $runtime 'csc.exe'
    $release = Get-ItemPropertyValue 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -Name Release
    if ($release -lt 528040 -or !(Test-Path -LiteralPath $compiler)) {
        throw 'This build requires the x64 .NET Framework 4.8 runtime or newer.'
    }

    $refs = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
    if (!(Test-Path -LiteralPath (Join-Path $refs 'mscorlib.dll'))) { $refs = $runtime }
    $options = @('/nologo', '/noconfig', '/nostdlib+', '/langversion:5', '/platform:x64',
                 '/codepage:65001', '/utf8output', '/optimize+')
    $assemblies = @('mscorlib', 'System', 'System.Core', 'System.Security', 'System.Xml',
                    'System.Runtime.Serialization', 'Microsoft.CSharp', 'System.Drawing', 'System.Windows.Forms',
                    'System.Xaml', 'WindowsBase', 'PresentationCore', 'PresentationFramework')
    foreach ($name in $assemblies) {
        $dll = Join-Path $refs "$name.dll"
        if (!(Test-Path -LiteralPath $dll)) { $dll = Join-Path $refs "WPF\$name.dll" }
        if (!(Test-Path -LiteralPath $dll)) { throw "Missing .NET Framework assembly: $name.dll" }
        $options += "/reference:$dll"
    }

    if ($Test) {
        if (!$Out) { $Out = 'bin\AllyHub.Checks.exe' }
        $options += '/target:exe', '/main:AllyHub.CheckMain'
        $sources = @('Catalog.cs', 'CatalogMerge.cs', 'Device.cs', 'UserStore.cs', 'tests\CheckMain.cs')
        $sources += @(Get-ChildItem -LiteralPath tests -Filter '*Checks.cs' -File | Sort-Object Name |
                      ForEach-Object { $_.FullName })
    } else {
        if (!$Out) { $Out = 'bin\AllyHub.exe' }
        $options += '/target:winexe', '/main:AllyHub.Program', '/win32manifest:app.manifest', '/win32icon:assets\AllyHub.ico',
                    '/resource:assets\PIA08329.jpg,AllyHub.PIA08329.jpg'
        $sources = @(Get-ChildItem -LiteralPath . -Filter '*.cs' -File | Sort-Object Name |
                     ForEach-Object { $_.FullName })
    }

    $destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Out)
    [void][System.IO.Directory]::CreateDirectory([System.IO.Path]::GetDirectoryName($destination))
    $options += "/out:$destination"
    & $compiler @options @sources
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "Built $destination"
    if ($Test) {
        & $destination
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}
catch {
    Write-Error -Message $_.Exception.Message -ErrorAction Continue
    exit 1
}
finally {
    Pop-Location
}
exit 0
