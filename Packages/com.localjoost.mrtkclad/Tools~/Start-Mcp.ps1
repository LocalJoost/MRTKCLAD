$ErrorActionPreference = 'Stop'
function Find-UnityProject($directory) {
    while ($directory -and -not ((Test-Path (Join-Path $directory.FullName 'Assets')) -and
        (Test-Path (Join-Path $directory.FullName 'ProjectSettings\ProjectVersion.txt')))) {
        $directory = $directory.Parent
    }
    $directory
}
# MRTKCLAD_PROJECT names the project outright. Otherwise: embedded and Git installs sit inside the project; a file: package
# elsewhere is started from the project folder.
$directory = if ($env:MRTKCLAD_PROJECT) { Find-UnityProject (Get-Item -LiteralPath $env:MRTKCLAD_PROJECT) } else { Find-UnityProject (Get-Item $PSScriptRoot) }
if (-not $directory) { $directory = Find-UnityProject (Get-Item -LiteralPath (Get-Location).Path) }
if (-not $directory) { throw 'No Unity project found above this CLAD installation or the current folder.' }
# Lists the tool names of older Unity CLIs (game_view, start) and of CLI 1.0+ (capture_game_view, editor_playmode_start).
& unity mcp --project-path $directory.FullName --tools ('clad_*,game_view,scene_view,start,stop,pause,get_hierarchy,list_open,' +
    'capture_game_view,capture_scene_view,editor_playmode_start,editor_playmode_stop,editor_playmode_pause,scene_get_hierarchy,scene_list_open')
exit $LASTEXITCODE
