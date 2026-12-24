param([string]$GameDir=$env:SE2Bin)
$ErrorActionPreference='Stop'
if (!$GameDir -or !(Test-Path -LiteralPath (Join-Path $GameDir 'Game2.Simulation.dll'))){
    throw 'Set SE2Bin to the Game2 folder or pass -GameDir.'
}
$metadata=Get-Content -LiteralPath "$PSScriptRoot/se2-orbita/plugin.json" -Raw|ConvertFrom-Json
if($metadata.id -ne 'se2-orbita' -or $metadata.main -ne 'Orbita.dll'){throw 'Unexpected plugin manifest'}
& dotnet build "$PSScriptRoot/Orbita.csproj" -c Release "-p:Game2Dir=$GameDir" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Build failed'}
$compiled="$PSScriptRoot/bin/Release/net9.0/Orbita.dll"
if([Reflection.AssemblyName]::GetAssemblyName($compiled).Version.ToString(3) -ne $metadata.version){throw 'Inconsistent release version'}
Copy-Item -LiteralPath $compiled -Destination "$PSScriptRoot/se2-orbita/Orbita.dll" -Force
