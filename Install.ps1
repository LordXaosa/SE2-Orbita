# Run with PowerShell 7. Does not start, stop, or inject into SE2.
# Only the se2-orbita files and its enabled entry are managed here.
$ErrorActionPreference='Stop'
$root=Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'SpaceEngineers2\PluginLoader'
$config=Join-Path $root 'config.json'
$dest=Join-Path $root 'Plugins\se2-orbita'
$dll=Join-Path $dest 'Orbita.dll'
$src=Join-Path $PSScriptRoot 'se2-orbita'
$old=[IO.File]::ReadAllText($config)
$data=$old | ConvertFrom-Json
if($data.enabled -isnot [Array]){throw 'Unexpected config schema'}
if((Test-Path -LiteralPath $dest) -and ((Get-Item -LiteralPath $dest).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected directory link'}
if(Test-Path -LiteralPath $dest){
  $manifest=Get-Content -Raw -LiteralPath (Join-Path $dest 'plugin.json') | ConvertFrom-Json
  if($manifest.id -ne 'se2-orbita' -or $manifest.main -ne 'Orbita.dll'){throw 'Unknown installation'}
}
$backup=Join-Path $root ('config.before-orbita.'+(Get-Date -Format yyyyMMdd-HHmmss-fff)+'.bak')
$previous=Get-ChildItem -LiteralPath $root -Filter 'config.before-orbita.*.bak' -File | Sort-Object Name -Descending | Select-Object -First 1
if($previous -and [IO.File]::ReadAllText($previous.FullName) -ceq $old){$backup=$previous.FullName}
else{[IO.File]::Copy($config,$backup,$false)}
New-Item -ItemType Directory -Path $dest -Force | Out-Null
foreach($name in 'Orbita.dll','plugin.json'){
  $from=Join-Path $src $name
  $to=Join-Path $dest $name
  if((Test-Path -LiteralPath $to) -and ((Get-Item -LiteralPath $to).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected file link'}
  if(!(Test-Path -LiteralPath $to) -or (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $from).Hash){
      # Swap a fully written file. Never modify bytes in a mapped DLL.
      $stage=$to+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
      [IO.File]::Copy($from,$stage,$false)
      if((Get-FileHash -LiteralPath $from).Hash -ne (Get-FileHash -LiteralPath $stage).Hash){throw 'Staging failed'}
      if(Test-Path -LiteralPath $to){
          $saved=$backup+'.'+$name+'.bak'
          if(Test-Path -LiteralPath $saved){$saved=$saved+'.'+[guid]::NewGuid().ToString('N')}
          [IO.File]::Replace($stage,$to,$saved)
      }else{[IO.File]::Move($stage,$to)}
  }
  if((Get-FileHash -LiteralPath $from).Hash -ne (Get-FileHash -LiteralPath $to).Hash){throw 'Copy failed'}
}
if($data.enabled -notcontains $dll){
  $data.enabled=@($data.enabled)+$dll
  $tmp=$backup+'.tmp'
  if((Test-Path -LiteralPath $tmp) -and ((Get-Item -LiteralPath $tmp).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected temp file link'}
  [IO.File]::WriteAllText($tmp,($data|ConvertTo-Json -Depth 60),[Text.UTF8Encoding]::new($false))
  if([IO.File]::ReadAllText($config) -cne $old){throw 'Config changed, run again'}
  [IO.File]::Move($tmp,$config,$true)
}
$actual=[IO.File]::ReadAllText($config)|ConvertFrom-Json
if($actual.enabled -notcontains $dll){throw 'Not enabled'}
"Enabled $dll"
"Backup $backup"
"Total enabled $($actual.enabled.Count)"
