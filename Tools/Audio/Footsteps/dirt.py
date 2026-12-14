"""Offline road variants derived from the study's original leaf-litter stems."""

from steps import GAITS, OUT, RATE, encode, silence, step


def render_dirt():
    preview = silence(12)
    clips = {}
    for group, (gait, (_, _, _, interval)) in enumerate(GAITS.items()):
        for index in range(4):
            src = step("leaves", gait, index)[0]
            # Keep the pressure transient and a trace of grit. Taper the filter tail.
            road = silence(.55)
            smooth = 0
            for i, value in enumerate(src):
                smooth += .30 * (value - smooth)
                road[i] = (.61*smooth + .12*value) * min(1, (len(src)-1-i)/120)
            clips[f"dirt_{gait}_{index+1:02}"] = [road]
            offset = round((group*4 + .18 + index*interval)*RATE)
            for i, value in enumerate(road):
                preview[offset+i] += value
    clips["dirt_comparison"] = [preview]
    return clips


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    for name, channels in render_dirt().items():
        (OUT / (name + ".wav")).write_bytes(encode(channels))
