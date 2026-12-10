#!/usr/bin/env bash
# Generates the clips the spikes play. Wants ffmpeg with libx264, libx265, libvpx, libaom or libsvtav1,
# libtheora, libvorbis, libopus and libmp3lame; a clip whose encoder is missing is skipped with a message
# (Homebrew's ffmpeg has no libtheora, libaom or libvorbis). Nothing generated here belongs in the repository.
set -euo pipefail

out="${1:?usage: make-test-media.sh <empty output folder>}"
mkdir -p "$out"
cd "$out"

encoders="$(ffmpeg -hide_banner -encoders 2>/dev/null)"
has() { grep -q " $1 " <<<"$encoders"; }

# Runs ffmpeg, unless one of the encoders it names is not in this build.
ff() {
    local previous="" argument
    for argument in "$@"; do
        if [[ "$previous" == -c:* ]] && [[ "$argument" != copy ]] && ! has "$argument"; then
            echo "skipped ${!#}: this ffmpeg has no $argument encoder" >&2
            return 0
        fi
        previous="$argument"
    done
    ffmpeg -hide_banner -loglevel error -y "$@"
}

# The built-in Vorbis encoder is experimental and stereo only, so it is the second choice.
if has libvorbis; then vorbis=(-c:a libvorbis); else vorbis=(-c:a vorbis -ac 2 -strict -2); fi
if has libaom-av1; then av1=(-c:v libaom-av1 -cpu-used 8); else av1=(-c:v libsvtav1 -preset 10 -svtav1-params log-level=0); fi
colour() { echo "color=$1:s=$2:r=30:d=$3"; }

# Four quadrants: red, lime / blue, white. 4 s, 640x360, with a tone.
quadrants="$(colour red 320x180 4)[a];$(colour lime 320x180 4)[b];$(colour blue 320x180 4)[c];$(colour white 320x180 4)[d];[a][b]hstack[t];[c][d]hstack[u];[t][u]vstack,format=yuv420p[v]"
ff -filter_complex "$quadrants" -f lavfi -i "sine=frequency=440:duration=4" -map "[v]" -map 0:a -c:v libx264 -c:a aac -movflags +faststart quad.mp4

ff -i quad.mp4 -c copy quad.mkv
ff -i quad.mp4 -c copy quad.mov
ff -i quad.mp4 -c:v libx265 -tag:v hvc1 -x265-params log-level=error -c:a copy quad_hevc.mp4
ff -i quad.mp4 -c:v libvpx "${vorbis[@]}" quad_vp8.webm
ff -i quad.mp4 -c:v libvpx-vp9 -c:a libopus quad_vp9.webm
ff -i quad.mp4 "${av1[@]}" -c:a copy quad_av1.mp4
ff -i quad.mp4 -c:v libtheora "${vorbis[@]}" quad.ogv
ff -i quad.mp4 -c:v mpeg4 -vtag XVID -c:a libmp3lame quad_mpeg4.avi
ff -i quad.mp4 -c:v wmv2 -c:a wmav2 quad.wmv
ff -display_rotation 90 -i quad.mp4 -c copy quad_rot90.mp4
cp quad.mp4 "space dir é.mp4"

for audio in "mp3 libmp3lame" "m4a aac" "wav pcm_s16le" "flac flac" "opus libopus"; do
    set -- $audio
    ff -f lavfi -i "sine=frequency=440:duration=3" -c:a "$2" "tone.$1"
done
ff -f lavfi -i "sine=frequency=440:duration=3" "${vorbis[@]}" tone.ogg
ff -f lavfi -i "sine=frequency=440:duration=3" -c:a alac tone_alac.m4a

# For AudioProbe: a tone long enough to try mute, volume and pause on, and one second each of 440, 550 and
# 660 Hz, so a lost start or end of the file shows as a missing step.
ff -f lavfi -i "sine=frequency=440:duration=8" -c:a pcm_s16le tone8.wav
ff -f lavfi -i "sine=frequency=440:duration=1" -f lavfi -i "sine=frequency=550:duration=1" -f lavfi -i "sine=frequency=660:duration=1" \
    -filter_complex "[0][1][2]concat=n=3:v=0:a=1" -c:a pcm_s16le steps.wav
for audio in "mp3 libmp3lame" "m4a aac" "flac flac" "opus libopus"; do
    set -- $audio
    ff -i steps.wav -c:a "$2" "steps.$1"
done
ff -i steps.wav "${vorbis[@]}" steps.ogg

# One colour per second (red, lime, blue, white), so a picture says where in the file it came from. A single
# keyframe makes an accurate seek decode forward; the second file has no B-frames, so no timestamp offset.
seconds="$(colour red 320x240 1)[a];$(colour lime 320x240 1)[b];$(colour blue 320x240 1)[c];$(colour white 320x240 1)[d];[a][b][c][d]concat=n=4:v=1,format=yuv420p[v]"
ff -filter_complex "$seconds" -map "[v]" -c:v libx264 -g 600 -keyint_min 600 -sc_threshold 0 seek.mp4
ff -filter_complex "$seconds" -map "[v]" -c:v libx264 -g 600 -keyint_min 600 -sc_threshold 0 -bf 0 seek_nob.mp4
ff -filter_complex "$seconds" -map "[v]" -c:v libx264 -g 15 -keyint_min 15 -sc_threshold 0 seek_gop15.mp4

ff -f lavfi -i "color=red:s=642x362:r=30:d=2" -pix_fmt yuv420p -c:v libx264 odd.mp4
ff -f lavfi -i "testsrc2=s=1920x1080:r=60:d=10" -pix_fmt yuv420p -c:v libx264 -preset fast big1080p60.mp4
ff -f lavfi -i "testsrc2=s=1920x1080:r=60:d=10" -pix_fmt yuv420p -c:v libx265 -tag:v hvc1 -x265-params log-level=error -preset fast big1080p60_hevc.mp4
ff -f lavfi -i "testsrc2=s=3840x2160:r=60:d=10" -pix_fmt yuv420p -c:v libx264 -preset ultrafast big2160p60.mp4
head -c 4000 quad.mp4 > truncated.mp4
echo "not a video" > garbage.mp4
echo "clips written to $out"
