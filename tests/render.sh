#!/usr/bin/env bash
set -eu
d=$(mktemp -d)
trap 'rm -f "$d/a video.mp4" "$d/b.mp4" "$d/bg.png" "$d/silent.mp4" "$d/ffmpeg" "$d/ffprobe"; rmdir "$d"' EXIT
ffmpeg -v error -f lavfi -i testsrc2=s=640x360:r=25 -f lavfi -i sine -t 1 "$d/a video.mp4"
ffmpeg -v error -f lavfi -i testsrc2=s=360x640:r=60000/1001 -f lavfi -i sine=frequency=800 -f lavfi -i sine=frequency=400 -map 0:v -map 1:a -map 2:a -t 1 "$d/b.mp4"
ffmpeg -v error -f lavfi -i color=red:s=1920x1080 -frames:v 1 "$d/bg.png"
mono bin/Release/AirSpeedFTP.Tests.exe render "$(command -v ffmpeg)" "$d/a video.mp4" "$d/b.mp4" "$d/bg.png"
ffmpeg -v error -f lavfi -i testsrc2=s=640x360:r=25 -t 1 -an "$d/silent.mp4"
mono bin/Release/AirSpeedFTP.Tests.exe render "$(command -v ffmpeg)" "$d/a video.mp4" "$d/silent.mp4" "$d/bg.png"
bash tests/parity.sh
# Simulate ENOMEM once, leaving a partial file. Only the retry may invoke the real encoder.
ln -s "$(command -v ffprobe)" "$d/ffprobe"
cat >"$d/ffmpeg" <<'SCRIPT'
#!/usr/bin/env bash
set -eu
if [[ "$*" == *"-filter_complex_threads 2"* ]]; then
  printf partial >"${!#}"
  echo 'Failed to inject frame into filter network: Cannot allocate memory' >&2
  exit 1
fi
[[ "$*" == *"-filter_complex_threads 1"* && "$*" == *"-loop 1 -framerate 1"* && ! -e "${!#}" ]] || exit 2
exec ffmpeg "$@"
SCRIPT
chmod +x "$d/ffmpeg"
mono bin/Release/AirSpeedFTP.Tests.exe recovery "$d/ffmpeg" "$d/a video.mp4" "$d/bg.png"
if [ "${1:-}" = "--publish" ]; then
  xvfb-run -a mono bin/Release/AirSpeedFTP.UiTests.exe publish "$(command -v ffmpeg)" "$d/a video.mp4"
fi
