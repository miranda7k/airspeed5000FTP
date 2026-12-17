#!/usr/bin/env bash
set -eu
d=$(mktemp -d)
trap 'rm -f "$d/a video.mp4" "$d/b.mp4" "$d/bg.png"; rmdir "$d"' EXIT
ffmpeg -v error -f lavfi -i testsrc2=s=640x360:r=25 -f lavfi -i sine -t 1 "$d/a video.mp4"
ffmpeg -v error -f lavfi -i testsrc2=s=360x640:r=24 -f lavfi -i sine=frequency=800 -f lavfi -i sine=frequency=400 -map 0:v -map 1:a -map 2:a -t 1 "$d/b.mp4"
ffmpeg -v error -f lavfi -i color=red:s=1920x1080 -frames:v 1 "$d/bg.png"
mono bin/Release/AirSpeedFTP.Tests.exe render "$(command -v ffmpeg)" "$d/a video.mp4" "$d/b.mp4" "$d/bg.png"
if [ "${1:-}" = "--publish" ]; then
  xvfb-run -a mono bin/Release/AirSpeedFTP.UiTests.exe publish "$(command -v ffmpeg)" "$d/a video.mp4"
fi
