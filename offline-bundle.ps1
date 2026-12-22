$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$root="C:\Program Files\dotnet"
$ver='9.0.2'
$null=[Reflection.Assembly]::LoadFrom("$root\sdk\9.0.200\Microsoft.NET.HostModel.dll")
$stage=(Resolve-Path stage).Path
$dest=(New-Item -Force -Type Directory dist).FullName
$work=(New-Item -Force -Type Directory host).FullName
$hostexe="$root\packs\Microsoft.NETCore.App.Host.win-x64\$ver\runtimes\win-x64\native\singlefilehost.exe"
[Microsoft.NET.HostModel.AppHost.HostWriter]::CreateAppHost($hostexe,"$work\LX04.exe",'LX04.dll',$true,"$stage\LX04.dll",$false,$false,$null)
$cfg=Get-Content "$stage\LX04.runtimeconfig.json" -Raw | ConvertFrom-Json -AsHashtable
$cfg.runtimeOptions.includedFrameworks=$cfg.runtimeOptions.frameworks
$cfg.runtimeOptions.Remove('frameworks')
$cfg.runtimeOptions.includedFrameworks | ForEach-Object {$_.version=$ver}
$cfg | ConvertTo-Json -Depth 12 | Set-Content "$work\LX04.runtimeconfig.json" -Encoding utf8NoBOM
$deps=Get-Content "$stage\LX04.deps.json" -Raw | ConvertFrom-Json -AsHashtable
$rid=$deps.runtimeTarget.name
$files=@{}
Get-ChildItem "$stage\*.dll" | ForEach-Object {$files[$_.Name]=$_.FullName}
foreach($fx in 'Microsoft.NETCore.App','Microsoft.WindowsDesktop.App'){
  $dir="$root\shared\$fx\$ver"
  $manifest=Get-Content "$dir\$fx.deps.json" -Raw | ConvertFrom-Json -AsHashtable
  foreach($key in $manifest.targets[$rid].Keys){
    $entry=$manifest.targets[$rid][$key]
    $new=@{}
    foreach($type in 'runtime','native','resources'){
      if(!$entry[$type]){continue}
      $new[$type]=@{}
      foreach($name in $entry[$type].Keys){
        if($name -match '^(coreclr|hostpolicy|hostfxr|clrjit|mscordaccore|mscordbi|clrgc|clretwrc|mscorrc)\.dll$'){continue}
        if($type -eq 'resources' -and $name -notmatch '^zh-Hans/'){continue}
        if($files.ContainsKey($name) -or !(Test-Path "$dir\$name")){continue}
        $files[$name]="$dir\$name"
        $new[$type][$name]=$entry[$type][$name]
      }
    }
    $deps.targets[$rid][$key]=$new
    $deps.libraries[$key]=$manifest.libraries[$key]
  }
}
$deps | ConvertTo-Json -Depth 30 | Set-Content "$work\LX04.deps.json" -Encoding utf8NoBOM
$specs=[Collections.Generic.List[Microsoft.NET.HostModel.Bundle.FileSpec]]::new()
foreach($name in 'LX04.exe','LX04.deps.json','LX04.runtimeconfig.json'){$files[$name]="$work\$name"}
foreach($name in $files.Keys){$specs.Add([Microsoft.NET.HostModel.Bundle.FileSpec]::new($files[$name],$name))}
$opts=[Microsoft.NET.HostModel.Bundle.BundleOptions]'BundleNativeBinaries,EnableCompression'
$b=[Microsoft.NET.HostModel.Bundle.Bundler]::new('LX04.exe',$dest,$opts,[Runtime.InteropServices.OSPlatform]::Windows,[Runtime.InteropServices.Architecture]::X64,[version]'9.0',$false,'LX04',$false)
$b.GenerateBundle($specs)
