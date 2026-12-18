param([string]$YakPath='C:/Program Files/Rhino 9/System/Yak.exe')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$version='3.2.0-dev.7'
$stage=Join-Path $root ('artifacts/combined/'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage -Force|Out-Null
. "$PSScriptRoot/release-paths.ps1"
$inputs=@(
  "$root/src/GHErrorAssistant/bin/Release/net10.0-windows/GHErrorAssistant.gha",
  "$root/src/GHErrorAssistant.GH2/bin/Release/net10.0-windows/GHErrorAssistant.GH2.rhp")
$versions=foreach($bin in $inputs){
  Assert-PublicBinaryPaths ([IO.File]::ReadAllBytes($bin))
  $v=[Diagnostics.FileVersionInfo]::GetVersionInfo($bin).ProductVersion
  if(($v -split '\+')[0] -ne $version){throw "Wrong product version $v"}
  Copy-Item -LiteralPath $bin -Destination $stage
  $v
}
if($versions[0] -ne $versions[1]){throw 'Build both adapters from the same commit'}
Copy-Item "$root/LICENSE","$root/THIRD-PARTY-NOTICES.md","$root/PRIVACY.md","$root/docs/v32/combined/README.md","$root/docs/v32/combined/manifest.yml" -Destination $stage
Copy-Item "$root/docs/branding/logo.png" "$stage/logo.png"
Push-Location $stage
try{
 & $YakPath build --platform win
 if($LASTEXITCODE){throw 'Yak failed'}
 $pkg=@(Get-ChildItem -File -Filter '*.yak')
 if($pkg.Count -ne 1 -or $pkg[0].Name -notlike "gh-error-assistant-$version-rh*-win.yak"){throw 'Unexpected package'}
 $archive=[IO.Compression.ZipFile]::OpenRead($pkg[0].FullName)
 try {
    $expected=@('GHErrorAssistant.gha','GHErrorAssistant.GH2.rhp','LICENSE','THIRD-PARTY-NOTICES.md','PRIVACY.md','README.md','manifest.yml','logo.png')
    if(Compare-Object $expected @($archive.Entries.FullName) -CaseSensitive){throw 'Payload mismatch'}
    foreach($entry in $archive.Entries){
      $stream=$entry.Open()
      try{
        if($entry.Name -eq 'manifest.yml'){
          $manifest=([IO.StreamReader]::new($stream)).ReadToEnd()
          if($manifest -notmatch '(?m)^name: gh-error-assistant\s*$' -or $manifest -notmatch "(?m)^version: $([regex]::Escape($version))\s*$" -or $manifest -notmatch '(?m)^platform: win\s*$'){throw 'Bad manifest'}
          Write-Output $manifest
        }else{
          $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
          if($hash -ne (Get-FileHash -LiteralPath "$stage/$($entry.Name)").Hash){throw 'Zip entry mismatch'}
          Write-Output "$hash  $($entry.Name)"
        }
      }finally{$stream.Dispose()}
    }
 }finally{$archive.Dispose()}
 $dest="$root/artifacts/combined/gh-error-assistant-$version-rh9_1-win.yak"
 [IO.File]::Copy($pkg[0].FullName,$dest,$false)
 Write-Output "$((Get-FileHash $dest).Hash)  $dest"
}finally{Pop-Location}
