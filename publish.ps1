$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'
dotnet publish (Join-Path $PSScriptRoot 'src\Caretify') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o $dist
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }
Copy-Item (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.txt') $dist
