param([string]$GameDir=$env:SE2Bin,[string[]]$Snapshots=@())
$ErrorActionPreference='Stop'
if(!$GameDir){throw 'Set SE2Bin or pass -GameDir.'}
$dotnet=Split-Path (Get-Command dotnet).Source
$csc=Get-ChildItem "$dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object { [version]$_.Directory.Parent.Parent.Name.Split('-')[0] } -Descending | Select-Object -First 1
$runtime=Get-ChildItem "$dotnet\shared\Microsoft.NETCore.App\9.0.*" -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if(!$runtime -or !$csc){throw 'Install x64 .NET 9 runtime and .NET SDK 8 or 9'}
$refs=Get-ChildItem $runtime.FullName -Filter *.dll | Where-Object Name -Match '^(netstandard|mscorlib|System\.(?!.*Native).*)\.dll$' | ForEach-Object {'-r:'+$_.FullName}
$refs+=Get-ChildItem $GameDir -Filter *.dll | Where-Object { $_.Name -match '^(VRage\.|Game2\.)' -and $_.Name -notmatch 'Native|Editor|Builder|CodeAnalysis|CodeGuard|Generator' } | ForEach-Object {'-r:'+$_.FullName}
$refs+=Get-ChildItem $GameDir -Filter *.dll | Where-Object Name -in 'Avalonia.Base.dll','Avalonia.Controls.dll','Avalonia.Headless.dll','Avalonia.Themes.Fluent.dll','ReactiveUI.dll' | ForEach-Object {'-r:'+$_.FullName}
$test=Join-Path ([IO.Path]::GetTempPath()) ('orbita-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $test | Out-Null
Copy-Item -LiteralPath "$GameDir\SpaceEngineers2.runtimeconfig.json" -Destination "$test\Check.runtimeconfig.json"
Push-Location $PSScriptRoot
try {
    & dotnet $csc.FullName -nologo -noconfig -nostdlib "-out:$test\Check.dll" @refs tests/Check.cs src/SamplePlan.cs src/SurfaceGrid.cs src/FleetCalculations.cs src/AdminCommands.cs src/Stocks.cs src/BlueprintFiles.cs src/AntennaSettings.cs src/RadarNetwork.cs src/RadioLinks.cs src/AntennaStore.cs
    if($LASTEXITCODE){throw 'Test build failed'}
    & dotnet "$test\Check.dll" $GameDir @Snapshots
    if($LASTEXITCODE){throw 'Tests failed'}
} finally {
    Pop-Location
    foreach($name in 'Check.runtimeconfig.json','Check.dll'){
        $file=Join-Path $test $name
        if(Test-Path -LiteralPath $file){[IO.File]::Delete($file)}
    }
    [IO.Directory]::Delete($test,$false)
}
