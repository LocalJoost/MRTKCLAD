<#
.SYNOPSIS
	Recompiles a Unity project that is open in the Editor, opens a scene and enters Play mode.

.DESCRIPTION
	Development helper for the live test suites. Stops Play mode if it is running, refreshes the asset database, waits for
	compilation, fails on compile errors, opens the scene and enters Play mode with background execution on for this Play
	session only. Needs the Unity CLI (`unity`) and the Editor open on the project.

.PARAMETER Project
	Folder of the Unity project. Defaults to this repository's main project.

.PARAMETER Scene
	Asset path of the scene to open, for example Packages/com.localjoost.mrtkclad/Tests/Scenes/CladTestScene.unity.
#>
[CmdletBinding()]
param(
	[string]$Project = (Split-Path -Parent $PSScriptRoot),
	[Parameter(Mandatory = $true)][string]$Scene
)
$ErrorActionPreference = 'Stop'
$Project = (Resolve-Path $Project).Path

function Invoke-Native([scriptblock]$command) {
	# Windows PowerShell 5 turns the error stream of a native program into terminating errors when errors stop the script.
	$previous = $ErrorActionPreference
	$ErrorActionPreference = 'Continue'
	try { (& $command 2>&1 | ForEach-Object { "$_" }) -join "`n" }
	finally { $ErrorActionPreference = $previous }
}

function Invoke-Unity([string[]]$arguments) {
	$output = Invoke-Native { & unity command @arguments --project-path $Project --result-only }
	if ($LASTEXITCODE -ne 0) { throw "unity command $($arguments -join ' ') failed: $output" }
	$output.Trim()
}

function Invoke-Eval([string]$code) {
	# Windows PowerShell 5 (and PowerShell 7 in Legacy mode) drops double quotes from arguments of native programs.
	if ($PSVersionTable.PSVersion.Major -lt 7 -or "$PSNativeCommandArgumentPassing" -eq 'Legacy') { $code = $code.Replace('"', '\"') }
	Invoke-Unity @('eval', '--code', $code)
}

function Wait-Editor([string]$playMode, [int]$seconds) {
	$deadline = (Get-Date).AddSeconds($seconds)
	do {
		Start-Sleep -Seconds 2
		$status = Invoke-Native { & unity command editor.status --project-path $Project }
		# The status line reads "ready" in Edit mode and "playing" in Play mode.
		if ($status -match 'status: (ready|playing)' -and $status -match 'compiling: false' -and $status -match 'domainReloadInProgress: false' -and $status -match "playMode: $playMode") { return }
	} until ((Get-Date) -gt $deadline)
	throw "The Editor did not reach playMode=$playMode within $seconds seconds: $status"
}

if ((Invoke-Native { & unity command editor.status --project-path $Project }) -notmatch 'playMode: stopped') {
	Invoke-Unity @('editor.playmode', 'stop') | Out-Null
	Wait-Editor 'stopped' 60
}
Invoke-Eval 'UnityEditor.AssetDatabase.Refresh(); return true;' | Out-Null
# A refresh that starts a compile reloads the scripting domain; give it a moment to begin before polling.
Start-Sleep -Seconds 5
Wait-Editor 'stopped' 300
if ((Invoke-Eval 'return UnityEditor.EditorUtility.scriptCompilationFailed;') -ne 'false') {
	throw "The project has compile errors; see the Unity console."
}
$sceneLiteral = $Scene.Replace('\', '/').Replace('"', '')
$opened = Invoke-Eval "var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); if (active.isDirty && !string.IsNullOrEmpty(active.path)) return `"dirty`"; UnityEditor.SceneManagement.EditorSceneManager.OpenScene(`"$sceneLiteral`"); return `"opened`";"
if ($opened -notmatch 'opened') { throw "The open scene has unsaved changes; save or discard them first." }
Invoke-Unity @('editor.playmode', 'start') | Out-Null
Wait-Editor 'playing' 120
Start-Sleep -Seconds 2
Invoke-Eval 'UnityEngine.Application.runInBackground = true; return true;' | Out-Null
Write-Host "Play mode: $sceneLiteral in $Project"
