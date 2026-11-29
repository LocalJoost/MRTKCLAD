<#
.SYNOPSIS
	Copies the Interaction Demos sample from the development project into the package's Samples~ folder.

.DESCRIPTION
	The sample is developed where Unity imports it (Assets/Samples/MRTKCLAD/<version>/Interaction Demos) so it can be
	opened, run and tested in this project. Package Manager ships samples from Samples~, which Unity does not import.
	Run this after changing the sample and before committing a release. The target folder is replaced, .meta files
	included, so GUIDs stay stable for people who import the sample.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$package = Join-Path $root 'Packages\com.localjoost.mrtkclad'
$version = (Get-Content (Join-Path $package 'package.json') -Raw | ConvertFrom-Json).version
$source = Join-Path $root "Assets\Samples\MRTKCLAD\$version\Interaction Demos"
$target = Join-Path $package 'Samples~\InteractionDemos'

if (-not (Test-Path $source)) { throw "Sample not found at $source. Move it to the folder of package version $version first." }
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
New-Item -ItemType Directory -Path $target | Out-Null
Copy-Item -Path (Join-Path $source '*') -Destination $target -Recurse -Force
$count = (Get-ChildItem $target -Recurse -File).Count
Write-Host "Copied $count files to $target"
