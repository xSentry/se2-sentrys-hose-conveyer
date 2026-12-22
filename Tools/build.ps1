param(
    [string]$Sdk = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Space Engineers 2 - Mod SDK",
    [switch]$Regenerate
)
$ErrorActionPreference='Stop'
$editor=Join-Path $Sdk Editor
$builder=Join-Path $editor 'VRage.ContentPipeline.Builder.exe'
$source=Join-Path $PSScriptRoot "../mods/Sentry's Hose Conveyer"
if ($Regenerate) {
    python "$PSScriptRoot\..\Assets\finish.py"
    if ($LASTEXITCODE) {throw "Finish generation failed"}
    & "$env:ProgramFiles\Blender Foundation\Blender 5.2\blender.exe" -b --python-exit-code 1 -P "$PSScriptRoot\..\Assets\build_models.py" -- $Sdk
    if ($LASTEXITCODE) {throw 'Blender export failed'}
    & "$env:ProgramFiles\Blender Foundation\Blender 5.2\blender.exe" -b --python-exit-code 1 -P "$PSScriptRoot\..\Assets\paint.py"
    if ($LASTEXITCODE) {throw 'Paint mask export failed'}
    python "$PSScriptRoot\generate.py" $Sdk
    if ($LASTEXITCODE) {throw 'Failed to generate block sources'}

}
python "$PSScriptRoot/hud.py" $Sdk
if ($LASTEXITCODE) {throw 'Failed to generate warning metadata'}
$scratch=[IO.Directory]::CreateTempSubdirectory('SentrySDK-')
try {
    $stage=Join-Path $scratch.FullName "Sentry's Hose Conveyer"
    New-Item -ItemType Directory -Force $stage | Out-Null
    Copy-Item -LiteralPath "$source/Assets","$source/Assets.meta","$source/Sentry's Hose Conveyer.vrgproj","$source/Content" -Destination $stage -Recurse
    $project=Join-Path $stage "Sentry's Hose Conveyer.vrgproj"
    Push-Location $editor
    try {
        $options=@('-p',$project,'--globalAssemblyDirs',$editor,'--globalProjectDirs',"$Sdk\GameData")
        & $builder @options
        if ($LASTEXITCODE) {throw "Content pipeline failed ($LASTEXITCODE)"}
        & $builder @options --generateCaches --metadata
        if ($LASTEXITCODE) {throw "Content pipeline failed ($LASTEXITCODE)"}
    } finally { Pop-Location }
    Get-ChildItem "$stage/Assets" -File | Where-Object Extension -in '.meta','.comptex','.model' | Copy-Item -Destination "$source/Assets" -Force
    Copy-Item -LiteralPath "$stage/Content" -Destination $source -Force -Recurse
    python "$PSScriptRoot/../Tests/content.py"
    if ($LASTEXITCODE) {throw 'Content verification failed'}
} finally {
    Remove-Item -LiteralPath $scratch.FullName -Recurse -Force
}
