# Restore Broiler.Documents.Codecs against locally packed Core or Media packages
# alongside NuGet.org.
[CmdletBinding()]
param(
    [string] $CoreArtifacts,
    [string] $PackagesDirectory,
    [string] $MediaArtifacts
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path $PSScriptRoot -Parent
if (-not $CoreArtifacts -and -not $MediaArtifacts) {
    $CoreArtifacts = Join-Path (Split-Path $repoRoot -Parent) 'Broiler.Documents\artifacts'
}
if (-not $PackagesDirectory) {
    $PackagesDirectory = Join-Path $repoRoot '.packages'
}
$localFeeds = [ordered]@{}
if ($CoreArtifacts) {
    $localFeeds['core-local'] = @{
        Path = $CoreArtifacts
        Packages = 'Broiler.Documents', 'Broiler.Documents.Model', 'Broiler.Documents.Pagination', 'Broiler.Documents.FormatCodes'
    }
}
if ($MediaArtifacts) {
    $localFeeds['media-local'] = @{
        Path = $MediaArtifacts
        Packages = 'Broiler.Media', 'Broiler.Media.Image', 'Broiler.Media.Image.Managed'
    }
}

$sources = foreach ($key in $localFeeds.Keys) {
    $path = [Security.SecurityElement]::Escape((Resolve-Path -LiteralPath $localFeeds[$key].Path).Path)
    "    <add key=`"$key`" value=`"$path`" />"
}
$mappings = foreach ($key in $localFeeds.Keys) {
    "    <packageSource key=`"$key`">"
    foreach ($package in $localFeeds[$key].Packages) {
        "      <package pattern=`"$package`" />"
    }
    '    </packageSource>'
}

$scratchConfig = Join-Path ([IO.Path]::GetTempPath()) ("broiler-codecs-nuget-" + [guid]::NewGuid() + ".config")
try {
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
$($sources -join "`n")
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <disabledPackageSources><clear /></disabledPackageSources>
  <packageSourceMapping>
    <clear />
$($mappings -join "`n")
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $scratchConfig -Encoding utf8

    & dotnet restore (Join-Path $repoRoot 'Broiler.Documents.Codecs.slnx') `
        --configfile $scratchConfig `
        --packages $PackagesDirectory `
        --no-http-cache `
        --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Local restore failed.' }
} finally {
    if (Test-Path $scratchConfig) { Remove-Item -LiteralPath $scratchConfig -Force }
}
