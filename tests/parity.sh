#!/usr/bin/env bash
set -eu
d=$(mktemp -d)
trap 'rm -f "$d"/{27,28,32}.mp4 "$d/out.mxf" "$d/idet"; rmdir "$d"' EXIT
for n in 27 28 32; do
 ffmpeg -v error -f lavfi -i testsrc2=s=1280x720:r=25 -f lavfi -i sine -t "$(awk "BEGIN{print $n/25}")" -threads 2 -preset ultrafast "$d/$n.mp4"
done
mono bin/Release/AirSpeedFTP.Tests.exe parity "$(command -v ffmpeg)" "$d"/{27,28,32}.mp4 "$d/out.mxf"
frames=$(ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=nb_read_frames -of default=nw=1:nk=1 "$d/out.mxf")
echo "Frames $frames"
((frames>=103 && frames<=105))
ffmpeg -i "$d/out.mxf" -vf idet -an -f null - 2>"$d/idet"
grep 'Multi frame detection' "$d/idet"
awk '/Multi frame detection/{for(i=1;i<=NF;i++){if($i=="TFF:")t=$(i+1);if($i=="BFF:")b=$(i+1)}}END{exit !(t>52 && b<=1)}' "$d/idet"
