#Requires -Version 7.0
param(
    [string]$GameDir='D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2',
    [string]$Output="$env:USERPROFILE\Desktop\Games\SE2",
    [switch]$Regenerate,
    [switch]$PackageOnly
)
$ErrorActionPreference='Stop'
$check=$null
Push-Location $PSScriptRoot
try {
    if($Regenerate){& ./Tools/build.ps1 -Regenerate}
    $project=(Resolve-Path "mods/Sentry's Hose Conveyer").Path
    $scripts=Join-Path $project 'Scripts/Simulation'
    $game=Get-Item (Join-Path $GameDir 'Game2.Game.dll')
    if($game.VersionInfo.FileVersion -ne '4.1.1.97'){throw 'Recheck the script references and bindings for this SE2 version.'}
    python Tests/content.py $project
    if($LASTEXITCODE){throw 'Asset checks failed'}
    python Tools/workshop.py --check
    if($LASTEXITCODE){throw 'Workshop previews are out of date'}
    $files=@(Get-Item "$project/Sentry's Hose Conveyer.vrgproj","$project/thumb.jpg"
             Get-ChildItem "$project/Content","$project/Scripts" -Recurse -File -Force)
    $names=@($files | ForEach-Object {[IO.Path]::GetRelativePath($project,$_.FullName).Replace('\','/')})
    if(Compare-Object (Get-Content Tests/Payload.txt) $names -CaseSensitive){throw 'Review changed payload against Tests/Payload.txt'}
    if($files | Where-Object {$_.Extension -in '.dll','.exe' -or ($_.Extension -in '.dds','.vrm','.jpg' -and $_.Length -lt 256)}){throw 'Unexpected binaries or missing LFS files'}
    dotnet run --project Tests/Mechanics -c Release
    if($LASTEXITCODE){throw 'Hose simulation checks failed'}
    dotnet run --project Tests/Compiler -c Release "-p:GameDir=$GameDir" -- $GameDir $scripts
    if($LASTEXITCODE){throw 'Retail script checks failed'}
    New-Item -ItemType Directory -Force dist | Out-Null
    $zip=Join-Path $PSScriptRoot 'dist/Sentry-Hose.zip'
    $stream=[IO.File]::Open($zip,'Create','ReadWrite')
    try{
        $archive=[IO.Compression.ZipArchive]::new($stream,'Create')
        try {
            foreach($name in ($names | Sort-Object)){
                $entry=$archive.CreateEntry($name)
                $entry.LastWriteTime=[DateTimeOffset]::Parse('2026-01-01T00:00:00Z')
                $inputFile=[IO.File]::OpenRead((Join-Path $project $name))
                try{
                    $outputFile=$entry.Open()
                    try{$inputFile.CopyTo($outputFile)}finally{$outputFile.Dispose()}
                }finally{$inputFile.Dispose()}
            }
        }finally{$archive.Dispose()}
    }finally{$stream.Dispose()}
    "$((Get-FileHash $zip).Hash)  Sentry-Hose.zip" | Set-Content "$zip.sha256" -Encoding ascii
    dotnet run --project Tools/WorkshopUpdate -c Release "-p:GameDir=$GameDir" -- $zip
    if($LASTEXITCODE){throw 'Offline Workshop package check failed'}
    $check=[IO.Directory]::CreateTempSubdirectory('SentryRelease-').FullName
    Expand-Archive -LiteralPath $zip -DestinationPath $check
    function Test-HoseInstallation([string]$Root) {
        foreach($name in $names){
            if((Get-FileHash -LiteralPath "$Root/$name").Hash -ne (Get-FileHash -LiteralPath "$project/$name").Hash){throw "File mismatch $name"}
        }
    }
    Test-HoseInstallation $check
    Write-Output "Verified $zip"
    if($PackageOnly){return}
    if(Get-Process SpaceEngineers2 -ErrorAction Ignore){throw 'Close the game before installing the verified archive.'}
    $install=[IO.Path]::GetFullPath((Join-Path $Output 'se2-sentry-hose-conveyer'))
    if($install -eq $PSScriptRoot -or (Test-Path "$install/.git")){throw 'Installation would overwrite a repository'}
    $target=Join-Path $install "Mods/Sentry's Hose Conveyer"
    if((Split-Path $target -Leaf) -cne (Split-Path $project -Leaf)){throw 'SE2 local folder must match the project name'}
    $backup=Join-Path $Output "Backups/Hose-$([guid]::NewGuid())"
    New-Item -ItemType Directory -Force "$install/Mods",$backup | Out-Null
    if(Test-Path $target){
        if(!(Test-Path -LiteralPath "$target/Sentry's Hose Conveyer.vrgproj") -and !(Test-Path -LiteralPath "$target/Sentry Hose.vrgproj")){throw 'Unexpected project in install directory'}
        Move-Item -LiteralPath $target -Destination "$backup/Sentry Hose"
    }
    try{
        Copy-Item -LiteralPath $check -Destination $target -Recurse
        Test-HoseInstallation $target
        Copy-Item -LiteralPath README.md,GUIDE.md -Destination $install -Force
    }catch{
        if(Test-Path $target){Move-Item -LiteralPath $target -Destination "$backup/incomplete"}
        if(Test-Path "$backup/Sentry Hose"){Move-Item -LiteralPath "$backup/Sentry Hose" -Destination $target}
        throw
    }
    Write-Output "Installed $($names.Count) verified files to $target"
} finally {
    Pop-Location
    if($check){Remove-Item -LiteralPath $check -Recurse -Force}
}
