param(
    [string]$GameDir='D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2',
    [string]$Output="$env:USERPROFILE\Desktop\Games\SE2",
    [switch]$UseInstalled
)
$ErrorActionPreference='Stop'
$folder='se2-sentry-hose-conveyer'
$install=Join-Path $Output $folder
$stage=$null
Push-Location $PSScriptRoot
try {
    if(!$UseInstalled){
        dotnet build Plugin -c Release "-p:GameDir=$GameDir" "-p:OutputPath=$install"
        if($LASTEXITCODE){throw 'Build failed'}
        $legacy=Join-Path $install 'Mods\Sentry Hose\Content\HoseHeavyGroup.def'
        if((Test-Path -LiteralPath $legacy) -and
            (Get-Content -LiteralPath $legacy -Raw | ConvertFrom-Json).'$Value'.Guid -eq 'fd88450b-54b6-5a42-a2c3-599651b5c9f3'){
            Remove-Item -LiteralPath $legacy
        }
    }
    $binary=Join-Path $install 'SentryHose.dll'
    $version=[Diagnostics.FileVersionInfo]::GetVersionInfo($binary).ProductVersion.Split('+')[0]
    if([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($binary)) -match 'SpawnSmoke|SaveTest|VisualTrial'){
        throw 'Diagnostic builds are excluded from release archives'
    }
    python Tests/content.py "$install\Mods\Sentry Hose"
    if($LASTEXITCODE){throw 'Content check failed'}
    dotnet run --project Tests -c Release
    if($LASTEXITCODE){throw 'Core tests failed'}
    dotnet run --project Tests -c Release --no-build -- --ledge
    if($LASTEXITCODE){throw 'Heavy ledge checks failed'}
    dotnet run --project RetailChecks -c Release -- $install $GameDir
    if($LASTEXITCODE){throw 'Retail API check failed'}
    $stage=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString()))
    $target=New-Item -ItemType Directory -Path "$($stage.FullName)\$folder"
    foreach($pattern in 'Mono.Cecil*.dll','MonoMod*.dll','SentryHose.dll','SentryHose.deps.json','SentryHose.example.json','THIRD-PARTY-NOTICES.txt'){
        Copy-Item "$install\$pattern" $target.FullName
    }
    New-Item -ItemType Directory -Path "$($target.FullName)\Mods" |Out-Null
    Copy-Item -LiteralPath "$install\Mods\Sentry Hose" -Destination "$($target.FullName)\Mods" -Recurse
    # The compiled .png files are DDS textures. Omit source-only artwork from the player guide.
    $readme=(Get-Content README.md -Raw -Encoding UTF8) -replace '<img src="Workshop/Assets/[^"]+"[^>]*> ', ''
    Set-Content "$install\README.md" $readme -Encoding UTF8
    Copy-Item "$install\README.md" $target.FullName
    $dist=Join-Path $PSScriptRoot 'dist'
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $archive=Join-Path $dist "Sentry-Hose-$version.zip"
    Compress-Archive -LiteralPath $target.FullName -DestinationPath $archive -Force
    (Get-FileHash $archive).Hash+"  "+[IO.Path]::GetFileName($archive)|Set-Content "$archive.sha256" -Encoding ASCII
    Get-Item $archive
} finally {
    Pop-Location
    if ($stage -and $stage.Parent.FullName -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')) {
        Remove-Item -LiteralPath $stage.FullName -Recurse -Force
    }
}
