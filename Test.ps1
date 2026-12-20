# Windows PowerShell 5.1 or PowerShell 7, Windows x64, .NET Framework 4.8.
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework compiler was not found.'
}
$src = $PSScriptRoot
$files = @('Transfer.cs', 'LocalDb.cs', 'LogMapper.cs') | ForEach-Object { Join-Path $src $_ }
$files += Join-Path $PSScriptRoot 'Regression.cs'
$base = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath
$name = 'CodexMove-tests-' + [Guid]::NewGuid().ToString('N')
$temp = (New-Item -ItemType Directory -Path (Join-Path $base $name)).FullName
try {
    $exe = Join-Path $temp 'Regression.exe'
    $refs = '/reference:System.IO.Compression.dll,System.IO.Compression.FileSystem.dll,System.Web.Extensions.dll'
    & $compiler /nologo /codepage:65001 /platform:x64 /target:exe "/out:$exe" $refs @files
    if ($LASTEXITCODE -ne 0) { throw 'Regression test compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Regression tests failed.' }
} finally {
    $actual = (Resolve-Path -LiteralPath $temp).ProviderPath
    if ($actual -eq [IO.Path]::GetFullPath((Join-Path $base $name)) -and
        -not ((Get-Item -LiteralPath $actual).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}

