$ErrorActionPreference = 'Stop'
$source = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$name = 'AllyHub-WindowChecks-' + [guid]::NewGuid().ToString('N')
$folder = [IO.Directory]::CreateDirectory((Join-Path $tempRoot $name)).FullName
$exe = Join-Path $folder 'window-check.exe'
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /target:winexe /platform:x64 /codepage:65001 /define:ALLYHUB_WINDOW_CHECK /r:System.Windows.Forms.dll "/out:$exe" (Join-Path $source 'Catalog.cs') (Join-Path $PSScriptRoot 'GameWindowChecks.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Could not compile window checks.' }
    $p = Start-Process -FilePath $exe -ArgumentList ('"' + $folder + '"') -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput (Join-Path $folder 'stdout') -RedirectStandardError (Join-Path $folder 'stderr')
    Get-Content -LiteralPath (Join-Path $folder 'stdout'),(Join-Path $folder 'stderr')
    if ($p.ExitCode -ne 0) { throw "Window checks failed ($($p.ExitCode))." }
} finally {
    $actual = (Resolve-Path -LiteralPath $folder).Path
    if ((Split-Path -Parent $actual) -ne $tempRoot -or (Split-Path -Leaf $actual) -ne $name) { throw 'Unexpected temporary directory.' }
    Remove-Item -LiteralPath $actual -Recurse -Force
}
