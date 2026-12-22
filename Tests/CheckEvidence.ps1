#Requires -Version 7.0
param([string]$Path=$PSScriptRoot)
$ErrorActionPreference='Stop'
function Read-HoseLog([string]$Name){
    $log=Get-Content -LiteralPath (Join-Path $Path "$Name.txt") -Raw
    if($log -match 'QA cargo failed|Assertion Failure|Exception'){throw "Errors in $Name"}
    return $log
}
$small=Read-HoseLog Retail
$large=Read-HoseLog Industrial
$restore=Read-HoseLog Reload
foreach($run in $small,$large){
    $counts=[regex]::Matches($run,'reach=True/True counts=([01]/[01])') | ForEach-Object {$_.Groups[1].Value}
    if(($counts -join ',') -ne '0/0,1/0,0/1,1/0,0/0,0/0,1/0,0/1,1/0,0/0'){throw 'Cargo counts failed'}
}
if($small -notmatch 'QA ready 25 heavy=False' -or $small -notmatch 'Finished save .*Success'){throw 'Compact or save failure'}
foreach($check in 'QA ready 150 heavy=True','QA ready 150 heavy=False','QA stowed 2','QA worn True sinks=3','Hose in hand'){
    if(!$large.Contains($check)){throw "Missing $check"}
}
if([regex]::Matches($restore,'Reload links=2 visible=2 manual=1 routes=2').Count -lt 2){throw 'Restore failed'}
Write-Output 'Recorded retail runs passed. Four round trips, two stowed reels, three suit consumers and two restored routes.'
$off=Read-HoseLog WithoutScripts
$on=Read-HoseLog WithScripts
if($off -match 'arguments:.*-loadScripts|Simulation ready' -or
   $off -notmatch 'Sentry''s Hose Conveyer needs -loadScripts\.' -or $off -notmatch 'LOADING_TIME_FULL\|Main'){
    throw 'Missing fallback warning evidence'
}
if($on -notmatch 'arguments:.*-loadScripts' -or $on -match 'Sentry''s Hose Conveyer needs -loadScripts'){
    throw 'Unexpected launch arguments or warning with scripts enabled'
}
foreach($message in 'Restored LoadingCompletedMessage','Restored ReloadingCompletedMessage',
    'Client ready','Simulation ready','Configured 3 reel definitions','LOADING_TIME_FULL|Main'){
    if(!$on.Contains($message)){throw "Missing $message"}
}
Write-Output 'Recorded warning fallback and both script-enabled notification restorations passed.'
$actions=Read-HoseLog Actions
$states=[regex]::Matches($actions,'states=Connected,Connected,([A-Za-z]+)') | ForEach-Object {$_.Groups[1].Value}
if(($states -join ',') -ne 'Stowed,Carrying,Backpack,Carrying,Dropped,Retracting,Stowed'){
    throw 'Unexpected action sequence or an existing connection was lost'
}
Write-Output 'Recorded pickup, backpack, drop and rewind cycle passed with two other connected hoses.'
$inventory = Read-HoseLog TerminalInventory
if ($inventory -match 'Inventory .* failed|INV transfer failed' -or
    $inventory -notmatch 'selectedRemote=True filters=2 rows=4 connected=4 remoteRows=4' -or
    $inventory -notmatch 'selectedRemote=False filters=1 rows=1 connected=1 remoteRows=0' -or
    [regex]::Matches($inventory,'INV transfer \(Success, 1, 1\)').Count -ne 2 -or
    $inventory -notmatch 'server=360 reel=1 ship=0,0,0' -or
    $inventory -notmatch 'server=600 reel=0 ship=(1,0,0|0,1,0|0,0,1)' -or
    $inventory -notmatch 'server=840 reel=1 ship=0,0,0') {
    throw 'Inventory screen selection, item round trip or live disconnection failed'
}
Write-Output 'Recorded terminal transfer and remote grid removal passed.'
