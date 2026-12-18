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

# Exercise both sequential conversion and stream-copy merge on the embedded FFmpeg version.
$clip = Join-Path $env:RUNNER_TEMP 'synthetic clip.mp4'
$background = Join-Path $env:RUNNER_TEMP 'synthetic-background.png'
& $encoder -nostdin -v error -f lavfi -i 'testsrc2=size=640x360:rate=25' -f lavfi -i sine -t 1 -threads 2 $clip
if ($LASTEXITCODE -ne 0) { throw 'Cannot prepare video' }
& $encoder -nostdin -v error -f lavfi -i 'color=red:size=1920x1080' -frames:v 1 $background
if ($LASTEXITCODE -ne 0) { throw 'Cannot prepare background' }
$portrait = Join-Path $env:RUNNER_TEMP 'portrait.mp4'
& $encoder -nostdin -v error -f lavfi -i 'testsrc2=s=360x640:r=60000/1001' -f lavfi -i sine=frequency=800 -f lavfi -i sine=frequency=400 -map 0:v -map 1:a -map 2:a -t 1 -threads 2 $portrait
if ($LASTEXITCODE) { throw 'Cannot prepare portrait' }
"RENDER_CLIP=$clip","RENDER_BG=$background","RENDER_PORTRAIT=$portrait" | Out-File -FilePath $env:GITHUB_ENV -Encoding utf8 -Append

# Exercise the low-memory command with the exact bundled Windows executables.
$renderer = New-Object AirSpeed.FfmpegRenderer -ArgumentList $encoder
$control = New-Object AirSpeed.TransferControl
$job = New-Object AirSpeed.RenderJob
$job.Profile = [AirSpeed.PublishFiles]::LoadProfile($profile)
$job.Inputs.Add($renderer.Source($clip,$control))
$job.Left = 1
$job.Right = 2
$job.Template = New-Object AirSpeed.Backdrop
$job.Template.ImagePath = $background
$job.Template.W = 1280
$job.Template.H = 720
$target = Join-Path $env:RUNNER_TEMP 'memory-recovery.mxf'
$planner = New-Object AirSpeed.JoinPlanner
$start = New-Object System.Diagnostics.ProcessStartInfo
$start.FileName = $encoder
$start.Arguments = $planner.Arguments($job,$target,$true)
$start.UseShellExecute = $false
$child = [Diagnostics.Process]::Start($start)
if (!$child.WaitForExit(60000)) { $child.Kill(); throw 'Recovery timed out' }
if ($child.ExitCode -ne 0) { throw 'Recovery conversion failed' }
$renderer.Validate($target,$job.Profile,$control)
if ([Math]::Abs($renderer.Source($target,$control).Seconds - 1.0) -gt 0.1) { throw 'Recovery duration mismatch' }
