"""Encode a Windows Movie Maker take. Called by capture-intro.ps1 with a private output folder."""
import filecmp
import re
import subprocess
import sys
from pathlib import Path


ffmpeg, mode, count, source, destination = sys.argv[1:]
count, source, destination = int(count), Path(source), Path(destination)
duration = count / 30


def run(*args, data=None):
    return subprocess.run([ffmpeg, "-nostdin", "-v", "error", "-xerror", *args],
                          input=data, stdout=subprocess.PIPE, check=True).stdout


def verify_frames(movie, size, frames, seconds):
    # Decode, counting actual pictures and their timestamps. No ffprobe dependency.
    output = run("-i", movie, "-map", "0:v:0", "-fps_mode", "passthrough",
                 "-enc_time_base", "demux", "-f", "framecrc", "-").decode()
    ticks = re.search(r"#tb 0: (\d+)/(\d+)", output)
    samples = [line.split(",") for line in output.splitlines() if not line.startswith("#")]
    if not ticks or len(samples) != frames or f"#dimensions 0: {size}" not in output:
        raise ValueError(f"Expected {frames} frames at {size} in {movie.name}")
    end = int(samples[-1][2]) + int(samples[-1][3])
    if abs(end * int(ticks[1]) / int(ticks[2]) - seconds) >= .04:
        raise ValueError(f"Wrong duration in {movie.name}")


def verify_sound(path):
    pcm = run("-i", path, "-t", str(duration), "-map", "0:a:0", "-ac", "2",
              "-ar", "48000", "-f", "s16le", "-")
    samples = memoryview(pcm).cast("h")
    if mode != "incident" and len(samples) < (duration - .08) * 96000:
        raise ValueError(f"Truncated audio in {path.name}")
    # Same ident, early score and late score checks as encode-intro.swift.
    spans = [(0.1, 2.3), (3.4, 5.8), (25.6, 26.9)] if mode == "intro" else [(0, duration)]
    for start, end in spans:
        if not any(abs(x) > .005 * 32768 for x in samples[int(start*96000):int(end*96000)]):
            raise ValueError(f"Silent audio in {path.name} between {start} and {end} seconds")


def make_loop(images):
    # Sample the same indices and centisecond delays as the Swift encoder.
    start, length, width = {"intro": (265, 180, 640), "broadcast": (410, 290, 720),
                            "incident": (570, 305, 640)}[mode]
    frames = (length * 12 + 50) // 100
    ticks = [(i * length + frames // 2) // frames for i in range(frames)]
    pngs = b"".join(images[((start + t) * 30 + 50) // 100].read_bytes() for t in ticks)
    gif = destination / "loop.gif"
    for w in range(width, 399, -40):
        h = w * 800 // 1280
        filters = (f"scale={w}:{h}:flags=lanczos,split[a][b];[a]palettegen[p];"
                   f"[b][p]paletteuse,settb=1/100,setpts=round(N*{length}/{frames})")
        run("-y", "-f", "image2pipe", "-framerate", "100", "-c:v", "png", "-i", "-",
            "-filter_complex", filters, "-fps_mode", "passthrough", "-loop", "0",
            "-final_delay", str(length - ticks[-1]), gif, data=pngs)
        if gif.stat().st_size <= 6 * 1024 * 1024:
            verify_frames(gif, f"{w}x{h}", frames, length / 100)
            print(f"Verified looping GIF {w}x{h}, {frames} frames, {gif.stat().st_size} bytes")
            return
    raise ValueError("README GIF exceeds 6 MiB")


def encode():
    images = sorted(source.glob("frame*.png"))
    if len(images) < count:
        raise ValueError(f"Only {len(images)} of {count} frames were captured")
    first = re.fullmatch(r"frame(\d+)\.png", images[0].name)
    if not first:
        raise ValueError("Expected numbered frame PNGs from Godot")
    pattern = f"frame%0{len(first[1])}d.png"
    offset = int(first[1])
    if any(images[i].name != pattern % (i + offset) for i in range(count)):
        raise ValueError("Missing or out-of-sequence frame")
    lead = 72 if mode == "intro" else 0
    if lead and all(filecmp.cmp(images[0], f, shallow=False) for f in images[1:lead]):
        raise ValueError("Frozen studio ident")
    for i in range(lead + 7, count, 7):
        if filecmp.cmp(images[i-7], images[i], shallow=False):
            raise ValueError(f"Repeated frames at {i}. Keep the recording window visible.")
    sound, movie = source / "frame.wav", destination / "movie.mp4"
    verify_sound(sound)
    run("-framerate", "30", "-start_number", str(offset), "-i", source / pattern,
        "-i", sound, "-map", "0:v:0", "-map", "1:a:0", "-t", str(duration),
        "-vf", "scale=1280:800:flags=lanczos,setsar=1", "-pix_fmt", "yuv420p",
        "-c:v", "libx264", "-profile:v", "high", "-b:v", "10M", "-g", "30",
        "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
        "-movflags", "+faststart", movie)
    verify_frames(movie, "1280x800", count, duration)
    verify_sound(movie)
    print(f"Verified H.264 and AAC, 1280x800, {count} frames at 30 fps, {duration}s")
    make_loop(images)


try:
    encode()
except (OSError, ValueError, subprocess.CalledProcessError) as error:
    sys.exit(f"Movie encoding failed. {error}")
