"""Extract only TrackLab's three original engineer calls from the John banks."""
from pathlib import Path
import hashlib
import json
import wave


def recovery_bank(source: Path) -> bytes:
    parts = []
    for bank, cue, length in (("Pit", "park", 34000), ("Impact", "flatbed", 35120), ("Impact", "secured", 37520)):
        stem = source / ("Engineer" + bank)
        start, count = json.loads(stem.with_suffix(".json").read_text(encoding="utf-8"))[cue]
        with wave.open(str(stem.with_suffix(".wav")), "rb") as speech:
            if speech.getparams()[:3] != (1, 2, 16000) or count != length:
                raise ValueError(f"Unexpected engineer audio format for {cue}")
            speech.setpos(start)
            parts.append(speech.readframes(count))
    audio = b"".join(parts)
    if hashlib.sha256(audio).hexdigest() != "dd8ab7a5725e1ca10bfab729ac0c05c3f0d09ca4b77c67576ef3a5fb6ff359db":
        raise ValueError("Review recovery dialogue and sample offsets before packaging")
    return audio


def prepare(root: Path) -> None:
    data = recovery_bank(root / "Assets/Radio")
    output = root / "Unreal/Content/Inspection/Radio/Recovery.pcm"
    output.parent.mkdir(parents=True, exist_ok=True)
    if not output.is_file() or output.read_bytes() != data:
        output.write_bytes(data)
    print(f"Prepared engineer recovery calls ({len(data)} bytes)")


if __name__ == "__main__":
    prepare(Path(__file__).resolve().parents[2])
