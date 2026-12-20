$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework compiler was not found.'
}
$src = @('Window.cs', 'Transfer.cs', 'LocalDb.cs', 'LogMapper.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$out = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$exe = Join-Path $out 'CodexMove.exe'
$libs = '/reference:System.Web.Extensions.dll,System.Windows.Forms.dll,System.Drawing.dll,System.IO.Compression.dll,System.IO.Compression.FileSystem.dll'
& $compiler /target:winexe /platform:x64 /optimize+ /codepage:65001 /nologo "/out:$exe" $libs @src
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
$package = @($exe)
foreach ($name in @('CodexMove.exe.config', 'QuickStart.txt')) {
    $copy = Join-Path $out $name
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $copy -Force
    $package += $copy
}
$zip = Join-Path $out 'CodexMove-Windows-x64.zip'
Compress-Archive -LiteralPath $package -DestinationPath $zip -CompressionLevel Optimal -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256 | Format-List Path,Hash
