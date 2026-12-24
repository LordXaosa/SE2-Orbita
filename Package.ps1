# Build and test before packaging. No saves, logs or local game files.
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$out=Split-Path $root -Parent
$html=Get-Content -Raw -LiteralPath "$root/src/web/index.html"
$css=Get-Content -Raw -LiteralPath "$root/src/web/style.css"
$js=Get-Content -Raw -LiteralPath "$root/src/web/map.js"
$journal=Get-Content -Raw -LiteralPath "$root/src/web/journal.js"
$fleet=Get-Content -Raw -LiteralPath "$root/src/web/fleet.js"
$expedition=Get-Content -Raw -LiteralPath "$root/src/web/expedition.js"
$html=$html.Replace('<script src="expedition.js"></script>',"<script>$expedition</script>")
foreach($name in 'words.js','locale.js','desk.js','veins.js','frontier.js','operations.js','layout.js','aerial.js'){
  $code=Get-Content -Raw -LiteralPath "$root/src/web/$name"
  $html=$html.Replace(('<script src="'+$name+'"></script>'),"<script>$code</script>")
}
$economy=Get-Content -Raw -LiteralPath "$root/src/web/economy.js"
$html=$html.Replace('<script src="economy.js"></script>',"<script>$economy</script>")
$admin=Get-Content -Raw -LiteralPath "$root/src/web/admin.js"
$html=$html.Replace('<script src="admin.js"></script>',"<script>$admin</script>")
$html=$html.Replace('<script src="fleet.js"></script>',"<script>$fleet</script>")
$html=$html.Replace('<script src="journal.js"></script>',"<script>$journal</script>")
$demo=Get-Content -Raw -LiteralPath "$root/tests/demo.json"
if(!($demo|ConvertFrom-Json).bodies){throw 'Demo data missing'}
$html=$html.Replace('<link rel="stylesheet" href="style.css">',"<style>$css</style>").Replace('<script src="map.js"></script>',"<script>window.orbitaDemo=$demo</script><script>$js</script>")
if(!$html.Contains('function drawDeposits(')){throw 'Demo embedding failed'}
[IO.File]::WriteAllText("$out/Demo.html",$html)
function Write-OrbitaArchive([string]$Name,[hashtable]$Entries){
    $tmp=Join-Path $out ($Name+'.'+[guid]::NewGuid().ToString('N')+'.tmp')
    $zip=[IO.Compression.ZipFile]::Open($tmp,'Create')
    try{
        foreach($item in ($Entries.Keys|Sort-Object)){
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$Entries[$item],$item)
        }
    }finally{$zip.Dispose()}
    $zip=[IO.Compression.ZipFile]::OpenRead($tmp)
    try{
        if($zip.Entries.Count -ne $Entries.Count){throw 'Missing files'}
        foreach($entry in $zip.Entries){
            $stream=$entry.Open()
            try{$hash=(Get-FileHash -InputStream $stream).Hash}finally{$stream.Dispose()}
            if($hash -ne (Get-FileHash -LiteralPath $Entries[$entry.FullName]).Hash){throw $entry.FullName}
        }
    }finally{$zip.Dispose()}
    [IO.File]::Move($tmp,(Join-Path $out $Name),$true)
    "Verified $Name ($($Entries.Count) files)"
}
$loader=@{'Orbita.dll'="$root/se2-orbita/Orbita.dll";'plugin.json'="$root/se2-orbita/plugin.json"}
$entries=@{'Demo.html'="$out/Demo.html"}
foreach($file in $loader.Keys){$entries['Orbita/se2-orbita/'+$file]=$loader[$file]}
foreach($file in 'Build.ps1','Install.ps1','Package.ps1','Test.ps1','Release.ps1','README.md','CHANGELOG.md','Orbita.csproj','tests/demo.json','.github/workflows/release.yml'){
    $entries["Orbita/$file"]="$root/$file"
}
foreach($pattern in 'docs/*.md','src/*.cs','src/web/*.css','src/web/*.js','src/web/*.html','tests/*.cs','tests/*.cjs'){
    foreach($f in Get-ChildItem -File -Path (Join-Path $root $pattern)){
        $entries['Orbita/'+[IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')]=$f.FullName
    }
}
Write-OrbitaArchive 'Orbita-SE2.zip' $entries
Write-OrbitaArchive 'se2-orbita.zip' $loader
$hashes=foreach($name in 'Orbita-SE2.zip','se2-orbita.zip'){
    (Get-FileHash -LiteralPath (Join-Path $out $name)).Hash.ToLowerInvariant()+'  '+$name
}
[IO.File]::WriteAllLines("$out/SHA256SUMS.txt",[string[]]$hashes,[Text.Encoding]::ASCII)
