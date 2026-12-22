#Requires -Version 7.0
param(
    [string]$Output="$env:USERPROFILE\Desktop\Games\SE2",
    [switch]$Unregister
)
$ErrorActionPreference='Stop'
if(Get-Process SpaceEngineers2 -ErrorAction Ignore){throw 'Close SE2 before editing the local project index.'}
$index=Join-Path $env:APPDATA 'SpaceEngineers2/Temp/LocalMods/ModIndex'
$dir=[IO.Path]::GetFullPath((Join-Path $Output "se2-sentry-hose-conveyer/Mods/Sentry's Hose Conveyer"))
$id='dbf60043-847a-4cc7-98e9-672d4acf389b'
if(!(Test-Path $index)){throw 'Launch the game once or create the local index with the SDK first.'}
$data=Get-Content $index -Raw | ConvertFrom-Json -AsHashtable
$projects=$data.'$Value'.Projects
if($data.'$Type' -ne 'VRage:Keen.VRage.Core.Project.ModIndex' -or $null -eq $projects){throw 'Unknown index format'}
$previous=Join-Path (Split-Path $dir) 'Sentry Hose'
$legacy=[IO.Path]::GetFullPath((Join-Path $Output "se2-sentry-hose-conveyer/ScriptMod/Mods/Sentry Hose"))
if($projects[$id] -and $projects[$id] -notin @($dir,$previous,$legacy)){throw 'A different local copy is registered.'}
if($Unregister){
    if(!$projects.Contains($id)){return}
    $projects.Remove($id)
}else{
    if(!(Test-Path -LiteralPath "$dir/$(Split-Path $dir -Leaf).vrgproj")){throw 'Missing matching local project manifest'}
    if(!(Test-Path "$dir/Scripts/Simulation/HoseSystem.cs")){throw 'Missing installed scripts'}
    if($projects[$id] -eq $dir){return}
    $projects[$id]=$dir
}
$backup=Join-Path $Output "Backups/ModIndex-$([guid]::NewGuid()).json"
New-Item -ItemType Directory -Force -Path (Split-Path $backup) | Out-Null
Copy-Item -LiteralPath $index -Destination $backup
try {
    $data | ConvertTo-Json -Depth 50 | Set-Content -LiteralPath $index -Encoding utf8NoBOM
    $check=(Get-Content $index -Raw | ConvertFrom-Json -AsHashtable).'$Value'.Projects
    if($projects.Count -ne $check.Count){throw 'Index entry count mismatch'}
    foreach($key in $projects.Keys){if($projects[$key] -ne $check[$key]){throw 'Index entry mismatch'}}
} catch {
    Copy-Item -LiteralPath $backup -Destination $index -Force
    throw
}
Write-Host "Verified local index. Previous copy saved to $backup"
