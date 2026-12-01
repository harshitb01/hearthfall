"""Render Hearthfall's built-in music as WAV files using only the standard library."""

from array import array
import math
from pathlib import Path
import sys
import wave


# Each row is a measure, starting with a bass note followed by melody notes (MIDI pitches).
PIECES = {
    "First Snow": (0.46, [
        (48, 67, 72, 76, 74), (45, 72, 69, 64, 67),
        (41, 69, 72, 77, 76), (43, 74, 71, 69, 67),
        (48, 76, 79, 84, 79), (40, 76, 74, 71, 67),
        (41, 69, 72, 74, 71), (48, 67, 64, 60, 72),
    ]),
    "Fireside Waltz": (0.43, [
        (50, 69, 65, 74), (46, 72, 70, 65), (41, 67, 72, 69),
        (48, 64, 67, 72), (50, 77, 76, 74), (46, 72, 74, 77),
        (45, 76, 73, 69), (50, 65, 69, 74),
    ]),
    "Lanterns in the Pines": (0.52, [
        (43, 74, 79, 83, 81), (47, 74, 71, 69, 74),
        (48, 76, 74, 72, 67), (45, 69, 72, 76, 79),
        (40, 83, 79, 76, 74), (48, 72, 79, 76, 72),
        (50, 69, 74, 81, 78), (43, 79, 74, 71, 67),
    ]),
    "Midnight Flurries": (0.34, [
        (45, 76, 81, 79, 72), (41, 77, 76, 72, 69),
        (48, 72, 76, 81, 79), (43, 74, 71, 74, 79),
        (45, 81, 84, 88, 84), (41, 81, 76, 77, 72),
        (40, 71, 76, 80, 76), (45, 72, 76, 81, 69),
    ]),
    "Winter Morning": (0.40, [
        (53, 72, 77, 79, 81), (50, 77, 74, 69, 72),
        (46, 77, 82, 81, 77), (48, 76, 74, 72, 76),
        (53, 81, 84, 89, 84), (45, 83, 79, 76, 72),
        (46, 74, 77, 74, 72), (53, 69, 72, 77, 77),
    ]),
}

SAMPLE_RATE = 22_050


def add_note(samples, start, length, pitch, volume):
    offset = round(start * SAMPLE_RATE)
    frames = round(length * SAMPLE_RATE)
    phase_step = math.tau * 440 * 2 ** ((pitch - 69) / 12) / SAMPLE_RATE
    for frame in range(frames):
        phase = phase_step * frame
        attack = min(1, frame / (0.012 * SAMPLE_RATE))
        decay = (1 - frame / (frames - 1)) ** 3
        tone = math.sin(phase) + 0.25 * math.sin(2 * phase) + 0.10 * math.sin(3 * phase)
        samples[offset + frame] += volume * attack * decay * tone


def write_piece(output, beat, measures):
    length = beat * sum(len(melody) - 1 for melody in measures)
    samples = [0.0] * round((length + 1.5) * SAMPLE_RATE)
    time = 0.0
    for bass, *melody in measures:
        add_note(samples, time, beat * len(melody), bass, 0.15)
        for pitch in melody:
            add_note(samples, time, beat * 2, pitch, 0.26)
            time += beat

    pcm = array("h", (round(sample * 32767) for sample in samples))
    if sys.byteorder != "little":
        pcm.byteswap()
    with wave.open(str(output), "wb") as track:
        track.setparams((1, 2, SAMPLE_RATE, 0, "NONE", "not compressed"))
        track.writeframes(pcm.tobytes())


if __name__ == "__main__":
    destination = Path(sys.argv[1])
    for title, (tempo, notes) in PIECES.items():
        write_piece(destination / f"{title}.wav", tempo, notes)
