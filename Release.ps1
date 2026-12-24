param([string]$GameDir=$env:SE2Bin,[string]$Tag)
$ErrorActionPreference='Stop'
$manifest=Get-Content "$PSScriptRoot/se2-orbita/plugin.json" -Raw|ConvertFrom-Json
if($Tag -and $Tag -cne ('v'+$manifest.version)){throw 'Tag must match plugin.json'}
& "$PSScriptRoot/Build.ps1" -GameDir $GameDir
& "$PSScriptRoot/Test.ps1" -GameDir $GameDir
& "$PSScriptRoot/Package.ps1"
