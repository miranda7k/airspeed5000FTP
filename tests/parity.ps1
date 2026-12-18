$ErrorActionPreference = 'Stop'
$ff = $env:THUMB_DECODER
$probe = Join-Path (Split-Path $ff) 'ffprobe.exe'
$dir = Join-Path $env:RUNNER_TEMP 'odd-fields'
New-Item -ItemType Directory $dir | Out-Null
$files = foreach ($n in 27,28,32) {
  $file = Join-Path $dir "$n.mp4"
  $duration = ($n/25.0).ToString([Globalization.CultureInfo]::InvariantCulture)
  & $ff -v error -f lavfi -i 'testsrc2=s=1280x720:r=25' -f lavfi -i sine -t $duration -threads 2 -preset ultrafast $file
  if ($LASTEXITCODE) { throw 'Error generating odd-field clip' }
  $file
}
$out = Join-Path $dir 'out.mxf'
& .\bin\Release\AirSpeedFTP.Tests.exe parity $ff @files $out
if ($LASTEXITCODE) { throw 'Parity render failed' }
$count = & $probe -v error -select_streams v:0 -count_frames -show_entries stream=nb_read_frames -of default=nw=1:nk=1 $out
if ($LASTEXITCODE -or [Math]::Abs([int]$count - 104) -gt 1) { throw "Unexpected frame count $count" }
$log = & $ff -i $out -vf idet -an -f null - 2>&1
if ($LASTEXITCODE) { throw 'idet failed' }
$line = $log | Where-Object { "$_" -match 'Multi frame detection' } | Select-Object -Last 1
Write-Host "$count frames. $line"
if ("$line" -notmatch 'TFF:\s*(\d+)\s+BFF:\s*(\d+)' -or [int]$Matches[1] -le 52 -or [int]$Matches[2] -gt 1) { throw 'Unexpected field parity' }
