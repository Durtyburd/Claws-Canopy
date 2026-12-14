"""Known interruptions in memory. No device, Unity or capture writes."""
from verify_cover_audio import ROOT, identify, pcm, require, tail, timeline
from test_dino_mix import mix


def exercise(duration, key="Iguanodon_walk_2", ambiguous=False):
    ears,_ = mix([])
    source,hz = pcm(ROOT/"DinosaurSteps"/(key+".wav"))
    if ambiguous:
        rival,_ = pcm(ROOT/"DinosaurSteps/Iguanodon_walk_1.wav")
        source = [(a+b)/2 for a,b in zip(source,rival)]
    start = 141312
    for ear in ears:
        for j in range(round(hz*duration)):
            a,b = source[j],source[min(j+1,len(source)-1)]
            ear[start+2*j] += round(.17*a)
            ear[start+2*j+1] += round(.085*(a+b))
    try:
        clock,events = identify(ears,48000,interrupted=True)
    except ValueError as error:
        if ambiguous and "Ambiguous interrupted onset" in str(error):
            print("PASS rejected two-take mixture",error)
            return
        raise
    require(not ambiguous,"Accepted mixed takes")
    require(len(events)==1 and events[0][1]==key,"Lost contact")
    first,cut,model,actual = tail(ears,48000,clock,events[0])
    # The very end of a complete decay rounds to zero at this PCM16 gain.
    last = max(i for i in range(round(hz*duration)) if round(.17*source[i]))/hz
    print("known",duration,"last nonzero",last,"estimated",cut/48000)
    assert abs(first-start)<=1 and abs(cut/48000-last)<.015


def trace():
    rows = []
    for i,mark in enumerate(["release","start","white","mute","hide","-"]):
        rows.append(dict(actor="19",mark=mark,frame=i,cursor=i*960,realtime=i*.02,
                         network=9 if i==5 else i,hideStart=4,grounded="True",state="Roam",
                         active=int(i in (1,2)),epoch=min(2,(i+1)//2),mode="Ecology" if i<3 else
                         "TreeApproach" if i==3 else "TreeHide",concealed=i>=4,hiding=i>=4,
                         goal=i>=3,sight=i==2,white=i>=2,starts=int(i>0),sends=int(i>0),
                         clip="Iguanodon_walk_2" if i==1 else "-"))
    rows = [{k:str(v) for k,v in row.items()} for row in rows]
    timeline(rows,False)
    for i,k,v in [(3,"mode","Watch"),(2,"active","0"),(4,"starts","2"),(4,"active","1"),
                  (4,"concealed","False"),(5,"network","7")]:
        bad = [r.copy() for r in rows]
        bad[i][k] = v
        try:
            timeline(bad,False)
        except ValueError:
            continue
        raise AssertionError(k)
    print("PASS trace rejection controls")


if __name__=="__main__":
    trace()
    exercise(4096/48000,ambiguous=True)
    exercise(4096/48000)
    for duration in (.10,.20,.30,.50):
        exercise(duration)
    exercise(.15,"Iguanodon_walk_1")
