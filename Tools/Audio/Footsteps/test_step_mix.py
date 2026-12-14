"""In-memory mock of a six-second listener trial. No playback or device access."""

from array import array
from contextlib import redirect_stdout
from io import BytesIO, StringIO
from math import log10
from pathlib import Path
from unittest.mock import patch
import wave

from pcm_match import ROOT, pcm
from verify_step_mix import compare, relative_levels, verify


def synthetic(trial="timber_walk"):
    rate = 48000
    with wave.open(str(ROOT/"ForestNight/ancient_canopy_loop.wav"),"rb") as f:
        loop = array("h",f.readframes(f.getnframes()))
    frames = rate*6
    stereo = array("h")
    for i in range(frames):
        j = 2*(i//2+19*24000)
        for side in range(2):
            a,b = loop[(j+side)%len(loop)],loop[(j+2+side)%len(loop)]
            stereo.append(round((a if i%2==0 else (a+b)/2)*.52))
    rows = []
    crouch = trial=="leaves_crouch"
    truth = []
    for k,take in enumerate((3,1,2,4) if crouch else (3,1,2,4,1,3)):
        name = f"{trial}_0{take}"
        stem,_ = pcm(ROOT/"ForestSteps"/(name+".wav"))
        start = round(rate*((1.96+.71*k) if crouch else (1.74+.48*k)))
        rows.append(f"{start-1024}\t{name}")
        step_power = bed_power = 0
        for i in range(len(stem)*2-2):
            j = i//2
            value = stem[j] if i%2==0 else (stem[j]+stem[j+1])/2
            for side in range(2):
                if i < .15*rate:
                    bed_power += stereo[(start+i)*2+side]**2
                    step_power += round(value*.36)**2
                stereo[(start+i)*2+side] += round(value*.36)
        truth.append(10*log10(step_power/bed_power))
    data = BytesIO()
    with wave.open(data,"wb") as w:
        w.setparams((2,2,rate,0,"NONE",""))
        w.writeframes(stereo.tobytes())
    return data.getvalue(), "\n".join(rows), truth


def main():
    original = wave.open
    def read_wav(path,mode):
        return original(BytesIO(data) if Path(path).name=="listener.wav" else path,mode)
    for trial in ("timber_walk","dirt_walk","leaves_crouch"):
        data, rows, truth = synthetic(trial)
        log = StringIO()
        def read_text(path,**kwargs):
            return trial if path.name=="trial.txt" else rows
        with patch("wave.open",read_wav), patch.object(Path,"read_text",read_text), \
                patch.object(Path,"is_file",return_value=trial!="timber_walk"), \
                patch("verify_step_mix.relative_levels",side_effect=relative_levels) as levels, redirect_stdout(log):
            verify(Path("synthetic"))
        print(log.getvalue())
        assert f"PASS {len(truth)}" in log.getvalue()
        if trial=="timber_walk":
            levels.assert_not_called()
        else:
            measured = [float(line.split()[-2]) for line in log.getvalue().splitlines() if "step vs canopy" in line]
            assert len(measured)==len(truth)
            error = max(abs(db-target) for db,target in zip(measured,truth))
            print("Maximum stereo margin error",round(error,4),"dB")
            assert error < .10
    names = [(i*48000,f"timber_walk_0{i}") for i in range(2,5)]
    actual = [(.95,i/48000,name) for i,name in names]
    fit = (0,1,1)
    for trial in ("leaves_crouch","dirt_walk","unknown"):
        try:
            compare(fit,actual,names,48000,trial)
        except ValueError:
            continue
        raise AssertionError("Accepted mismatched trial: "+trial)
    for description,lock,events in (
        ("missing canopy",None,actual),
        ("missing event",fit,actual[1:]),
        ("extra event",fit,actual+actual[:1]),
        ("wrong identity",fit,[(.96,2,"timber_walk_01")]+actual[1:]),
        ("stationary onset",fit,[(.96,.9,"timber_walk_02")]+actual[1:]),
        ("late onset",fit,[(.96,2.3,"timber_walk_02")]+actual[1:])):
        try:
            compare(lock,events,names,48000)
        except ValueError as e:
            print("Rejected",description,str(e))
        else:
            raise AssertionError(description)


if __name__ == "__main__":
    main()
