param(
    [string]$Sdk = "${env:ProgramFiles(x86)}\Steam\steamapps\common\Space Engineers 2 - Mod SDK",
    [switch]$Regenerate
)
$ErrorActionPreference='Stop'
$editor=Join-Path $Sdk Editor
$builder=Join-Path $editor 'VRage.ContentPipeline.Builder.exe'
$project=Join-Path $PSScriptRoot 'Sentry Hose.vrgproj'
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
Push-Location $editor
try {
    $options=@('-p',$project,'--globalAssemblyDirs',$editor,'--globalProjectDirs',"$Sdk\GameData")
    & $builder @options
    if ($LASTEXITCODE) {throw "Content pipeline failed ($LASTEXITCODE)"}
    & $builder @options --generateCaches --metadata
    if ($LASTEXITCODE) {throw "Content pipeline failed ($LASTEXITCODE)"}
    python "$PSScriptRoot\..\Tests\content.py"
    if ($LASTEXITCODE) {throw 'Content verification failed'}
} finally { Pop-Location }
