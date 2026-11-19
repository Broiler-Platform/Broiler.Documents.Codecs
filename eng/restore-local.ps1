# Restore Broiler.Documents.Codecs against locally packed Core packages in
# ../Broiler.Documents/artifacts alongside nuget.org (used before a Core
# preview is published to NuGet.org).
[CmdletBinding()]
param(
    [string] $CoreArtifacts,
    [string] $PackagesDirectory
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path $PSScriptRoot -Parent
if (-not $CoreArtifacts) {
    $CoreArtifacts = Join-Path (Split-Path $repoRoot -Parent) 'Broiler.Documents\artifacts'
}
if (-not $PackagesDirectory) {
    $PackagesDirectory = Join-Path $repoRoot '.packages'
}
$artifactsPath = (Resolve-Path $CoreArtifacts).Path
$escapedPath = [Security.SecurityElement]::Escape($artifactsPath)

$scratchConfig = Join-Path ([IO.Path]::GetTempPath()) ("broiler-codecs-nuget-" + [guid]::NewGuid() + ".config")
try {
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="core-local" value="$escapedPath" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" protocolVersion="3" />
  </packageSources>
  <disabledPackageSources><clear /></disabledPackageSources>
  <packageSourceMapping>
    <clear />
    <packageSource key="core-local">
      <package pattern="Broiler.Documents" />
      <package pattern="Broiler.Documents.Model" />
      <package pattern="Broiler.Documents.Pagination" />
      <package pattern="Broiler.Documents.FormatCodes" />
    </packageSource>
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
