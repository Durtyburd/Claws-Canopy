"""Compare the isolated development trial's actual PCM with observed local PlayOneShot IDs."""

from array import array
from math import log10
from pathlib import Path
from statistics import median
import sys
import wave

from pcm_match import ROOT, analyze, interpolate, pcm


def require(ok, message):
    if not ok:
        raise ValueError(message)


def compare(fit, hits, rows, rate, trial="timber_walk"):
    require(trial in ("timber_walk","dirt_walk","leaves_crouch"),f"Unknown trial {trial}")
    require(fit is not None, "Canopy not locked. Cannot verify listener output.")
    require(fit[2] > 0, "Canopy gain is not positive.")
    require(len(rows) >= 3, "Missing movement evidence")
    require(len(rows) == len(hits), f"Requested {len(rows)} clips, matched {len(hits)}. PCM: {hits}")
    last = 0
    offsets = []
    for i, ((frame, name), (score, onset, actual)) in enumerate(zip(rows, hits),1):
        request = frame / rate
        require(last < request and 1 <= request < 5.5, f"Invalid request time at event {i}")
        require(1 <= onset < 5.5, f"Step during stationary margin at {onset:.3f} s")
        require(name == actual, f"Event {i} requested {name}, matched {actual}")
        prefix = "timber_" if trial=="timber_walk" else trial+"_"
        require(name.startswith(prefix), f"Unexpected clip for {trial}: {name}")
        # Observations occur on the main thread. Allow for a frame and DSP buffering.
        require(abs(onset-request) <= .20, f"Event {i} offset {onset-request:+.3f} s exceeds 200 ms")
        offsets.append(onset-request)
        last = request
    require(any(name.startswith(trial+"_") for _,name in rows),f"No {trial} clip")
    return max(map(abs,offsets))


def stereo(path):
    with wave.open(str(path),"rb") as f:
        require(f.getnchannels()==2 and f.getsampwidth()==2,"Expected stereo PCM16")
        raw = array("h",f.readframes(f.getnframes()))
        return (raw[::2],raw[1::2]), f.getframerate()


def relative_levels(wav, fit, hits):
    """Jointly fit the two aligned waveforms per ear over the first 150 ms of contact."""
    capture, rate = stereo(wav)
    canopy, hz = stereo(ROOT/"ForestNight/ancient_canopy_loop.wav")
    phase, speed, _ = fit
    margins = []
    for _, onset, name in hits:
        stem, sr = pcm(ROOT/"ForestSteps"/(name+".wav"))
        first = round(onset*rate)
        indices = range(first,first+round(.15*rate))
        step = [interpolate(stem,(i/rate-onset)*speed*sr) for i in indices]
        ss = sum(v*v for v in step)
        step_power = bed_power = 0
        for signal, loop in zip(capture,canopy):
            bed = [interpolate(loop,(phase+i*speed/rate)*hz) for i in indices]
            x = signal[first:indices.stop]
            bb = sum(v*v for v in bed)
            sb = sum(s*b for s,b in zip(step,bed))
            xs = sum(v*s for v,s in zip(x,step))
            xb = sum(v*b for v,b in zip(x,bed))
            determinant = ss*bb-sb*sb
            require(determinant>0,"Unable to separate step and canopy")
            sg = (xs*bb-xb*sb)/determinant
            bg = (xb*ss-xs*sb)/determinant
            require(sg>0 and bg>0,f"Missing positive listener contribution for {name}")
            step_power += sg*sg*ss
            bed_power += bg*bg*bb
        margins.append(10*log10(step_power/bed_power))
    return margins


def verify(folder):
    wav = folder / "listener.wav"
    tag = folder / "trial.txt"
    trial = tag.read_text(encoding="utf-8-sig").strip() if tag.is_file() else "timber_walk"
    with wave.open(str(wav),"rb") as f:
        require(f.getnchannels()==2 and f.getnframes()==6*f.getframerate(),"Expected six seconds stereo")
    samples, rate = pcm(wav)
    rows = []
    for line in (folder/"steps.tsv").read_text(encoding="utf-8-sig").splitlines():
        frame, name = line.split("\t")
        rows.append((int(frame),name))
    fit, hits = analyze(samples,rate)
    for score,t,name in hits:
        print(f"{t:.5f} s  {name}  correlation={score:.3f}")
    worst = compare(fit,hits,rows,rate,trial)
    if trial != "timber_walk":
        margins = relative_levels(wav,fit,hits)
        for (_,t,name),db in zip(hits,margins):
            print(f"{t:.5f} s  {name}  step vs canopy {db:+.2f} dB")
        print(f"{trial} estimated stereo 150 ms RMS margin: median {median(margins):+.2f} dB "
              f"range {min(margins):+.2f} to {max(margins):+.2f} dB")
    print(f"PASS {len(rows)} identities and onsets, max observation offset {worst*1000:.1f} ms, "
          f"canopy phase={fit[0]:.4f}s rate={fit[1]:.6f} gain={fit[2]:.3f}")


if __name__ == "__main__":
    if len(sys.argv)!=2:
        sys.exit("Usage: python -B verify_step_mix.py <StepMixChecks/run-folder>")
    try:
        verify(Path(sys.argv[1]))
    except (ValueError, OSError, EOFError, wave.Error) as exc:
        sys.exit(f"FAIL {exc}")
