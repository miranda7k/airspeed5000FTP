$ErrorActionPreference = 'Stop'
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path 'bin/Release/AirSpeedFTP.exe').Path)
$profile = [Activator]::CreateInstance($app.GetType('AirSpeed.Profile'))
$tools = $app.GetType('AirSpeed.MediaTools')
$resolve = $tools.GetMethod('Resolve')
if (!$tools.GetProperty('Included').GetValue($null,$null)) { throw 'Missing embedded tools' }
$encoder = $resolve.Invoke($null,@($profile,$true))
$probe = Join-Path (Split-Path $encoder) 'ffprobe.exe'
foreach ($exe in @($encoder,$probe)) {
  if ((Get-FileHash $exe).Hash -ne (Get-FileHash (Join-Path 'obj/media' (Split-Path $exe -Leaf))).Hash) { throw "Wrong hash for $exe" }
  & $exe -version
  if ($LASTEXITCODE -ne 0) { throw "Failed to execute $exe" }
}
if ($encoder -ne $resolve.Invoke($null,@($profile,$false))) { throw 'Preview path mismatch' }
$sample = Join-Path $env:RUNNER_TEMP 'thumbnail-sample.mxf'
& $probe -v error -show_format $sample
if ($LASTEXITCODE -ne 0) { throw 'Cannot probe synthetic MXF' }
"THUMB_DECODER=$encoder" | Out-File -FilePath $env:GITHUB_ENV -Encoding utf8 -Append
