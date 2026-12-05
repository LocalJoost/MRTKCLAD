<#
.SYNOPSIS
	Runs every MRTKCLAD check on the development projects: one per supported MRTK line.

.DESCRIPTION
	For each project: the EditMode tests, the three live suites (each in a fresh Play session of the test scene) and the six
	Interaction Demos sequences. The projects must be open in the Unity Editor, out of Play mode, with saved scenes.

	The main project (MRTK 4) develops the sample in Assets. Other projects get it the way a user does: imported from the
	package's Samples~ through Package Manager, so run scripts/Sync-Sample.ps1 first when the sample changed.

.PARAMETER Projects
	Project folders. Defaults to the main project and TestProjects/MRTK3.

.PARAMETER Skip
	Parts to leave out: EditMode, Live, Demos.

.EXAMPLE
	scripts\Test-All.ps1
	scripts\Test-All.ps1 -Projects TestProjects\MRTK3 -Skip Live
#>
[CmdletBinding()]
param(
	[string[]]$Projects,
	[ValidateSet('EditMode', 'Live', 'Demos')][string[]]$Skip = @()
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Projects) { $Projects = @($root, (Join-Path $root 'TestProjects\MRTK3')) }
$package = Join-Path $root 'Packages\com.localjoost.mrtkclad'
$tools = Join-Path $package 'Tools~'
$version = (Get-Content (Join-Path $package 'package.json') -Raw | ConvertFrom-Json).version
$sample = "Assets/Samples/MRTKCLAD/$version/Interaction Demos"
$results = New-Object System.Collections.Generic.List[object]

function Invoke-Native([scriptblock]$command) {
	# Windows PowerShell 5 turns the error stream of a native program into terminating errors when errors stop the script.
	$previous = $ErrorActionPreference
	$ErrorActionPreference = 'Continue'
	try { (& $command 2>&1 | ForEach-Object { "$_" }) -join "`n" }
	finally { $ErrorActionPreference = $previous }
}

function Invoke-Eval([string]$project, [string]$code) {
	# Windows PowerShell 5 (and PowerShell 7 in Legacy mode) drops double quotes from arguments of native programs.
	if ($PSVersionTable.PSVersion.Major -lt 7 -or "$PSNativeCommandArgumentPassing" -eq 'Legacy') { $code = $code.Replace('"', '\"') }
	$output = Invoke-Native { & unity command eval --code $code --project-path $project --result-only }
	if ($LASTEXITCODE -ne 0) { throw "eval failed in ${project}: $output" }
	$output.Trim()
}

function Wait-Compiled([string]$project) {
	Start-Sleep -Seconds 5
	$deadline = (Get-Date).AddSeconds(300)
	do {
		Start-Sleep -Seconds 2
		$status = Invoke-Native { & unity command editor.status --project-path $project }
		if ($status -match 'status: ready' -and $status -match 'compiling: false') { return }
	} until ((Get-Date) -gt $deadline)
	throw "The Editor of $project did not become ready: $status"
}

function Add-Result([string]$line, [string]$name, [bool]$passed, [string]$detail = '') {
	$results.Add([pscustomobject]@{ MRTK = $line; Check = $name; Result = $(if ($passed) { 'PASS' } else { 'FAIL' }); Detail = $detail })
	Write-Host ("  {0}  {1} {2}" -f $(if ($passed) { 'PASS' } else { 'FAIL' }), $name, $detail)
}

foreach ($project in $Projects) {
	$project = (Resolve-Path $project).Path
	$manifest = Get-Content (Join-Path $project 'Packages\manifest.json') -Raw
	if ($manifest -notmatch 'org\.mixedrealitytoolkit\.input-(\d+)\.([\w.-]+?)\.tgz') { throw "No MRTK input tarball in the manifest of $project." }
	$line = "MRTK $($Matches[1]).$($Matches[2])"
	$mrtk3 = $Matches[1] -eq '3'
	Write-Host "`n=== $line  ($project)"
	if ((Invoke-Native { & unity command editor.status --project-path $project }) -notmatch 'playMode: stopped') {
		Invoke-Native { & unity command editor.playmode stop --project-path $project } | Out-Null
		Wait-Compiled $project
	}
	# The package's own test scene holds the MRTK 4 rig; for MRTK 3.x the package creates one with the rig that is installed.
	$testScene = 'Packages/com.localjoost.mrtkclad/Tests/Scenes/CladTestScene.unity'
	if ($mrtk3) {
		$testScene = 'Assets/MRTKCLAD/Scenes/CladTestScene.unity'
		if (-not (Test-Path (Join-Path $project $testScene))) {
			Invoke-Native { & unity command clad clad_create_test_scene --project-path $project } | Out-Null
			if ($LASTEXITCODE -ne 0) { throw "Could not create the test scene in $project." }
		}
	}
	$demoScene = "$sample/Scenes/InteractionDemos$(if ($mrtk3) { '-MRTK3' }).unity"
	if ($project -ne $root -and $Skip -notcontains 'Demos') {
		$imported = Invoke-Eval $project 'var s = System.Linq.Enumerable.First(UnityEditor.PackageManager.UI.Sample.FindByPackage("com.localjoost.mrtkclad", null)); return s.Import(UnityEditor.PackageManager.UI.Sample.ImportOptions.OverridePreviousImports | UnityEditor.PackageManager.UI.Sample.ImportOptions.HideImportWindow);'
		if ($imported -ne 'true') { throw "Could not import the sample into $project." }
		Wait-Compiled $project
	}
	$env:MRTKCLAD_PROJECT = $project
	try {
		if ($Skip -notcontains 'EditMode') {
			$output = Invoke-Native { & unity command test run --mode editor --filter LocalJoost.MRTKCLAD.Editor.Tests --filter-type assembly --project-path $project }
			$passed = ([regex]::Matches($output, '\sPassed\s')).Count
			$failed = ([regex]::Matches($output, '\sFailed\s')).Count
			Add-Result $line 'EditMode tests' ($failed -eq 0 -and $passed -gt 0) "($passed passed, $failed failed)"
		}
		if ($Skip -notcontains 'Live') {
			foreach ($suite in @(@('test_mcp.py', '--live'), @('test_interactions.py'), @('test_reliability.py'))) {
				& (Join-Path $PSScriptRoot 'Enter-Play.ps1') -Project $project -Scene $testScene | Out-Null
				$output = Invoke-Native { & python -B (Join-Path $tools $suite[0]) @($suite | Select-Object -Skip 1) }
				$ok = $LASTEXITCODE -eq 0
				$detail = if ($ok) { '' } else { "`n" + (($output -split "`n" | Where-Object { $_ -match 'FAILED|^\s+FAIL  |Error|assert' } | Select-Object -Last 6) -join "`n") }
				Add-Result $line "Live suite $($suite -join ' ')" $ok $detail
			}
			Invoke-Native { & unity command editor.playmode stop --project-path $project } | Out-Null
			Wait-Compiled $project
		}
		if ($Skip -notcontains 'Demos') {
			$sequences = 'buttons', 'hands', 'buttons-far', 'hands-far', 'hand-menu', 'hand-gestures' | ForEach-Object { "$sample/Sequences/$_.json" }
			$output = Invoke-Native { & python -B (Join-Path $tools 'run_sequences.py') --scene $demoScene --stop @sequences }
			foreach ($sequence in $sequences) {
				$name = [IO.Path]::GetFileNameWithoutExtension($sequence)
				Add-Result $line "Demo $name" ($output -match "(?m)^PASS\s+$([regex]::Escape($sequence))")
			}
			if ($LASTEXITCODE -ne 0) { Write-Host (($output -split "`n" | Where-Object { $_ -match 'FAIL |^\s{7}\S' } | Select-Object -Last 8) -join "`n") }
		}
	}
	finally {
		Remove-Item Env:MRTKCLAD_PROJECT -ErrorAction SilentlyContinue
	}
}

Write-Host ''
$results | Format-Table MRTK, Check, Result -AutoSize | Out-String | Write-Host
$failures = @($results | Where-Object Result -eq 'FAIL').Count
Write-Host $(if ($failures) { "$failures check(s) failed." } else { "All $($results.Count) checks passed." })
exit $(if ($failures) { 1 } else { 0 })
