"""Offline contract controls. The solo recording is never labeled live guest proof."""
from copy import deepcopy
import csv
import math
from pathlib import Path

from verify_guest_cover import live_age, measure, stereo, validate
from paired_gait_audio import BLOCKERS

PREVIEW = Path(__file__).resolve().parents[3]/"Builds/CrewPreview"


def reject(label,fn,*args):
    try:
        fn(*args)
    except ValueError as error:
        print("PASS rejected",label,error)
        return
    raise AssertionError(label)


def recorded_rest():
    # Exact guest subset from clean qjqnlzp9. No corresponding listener WAV.
    r = dict(actor=21,sequence=1,localEpoch=1,realtime=19.267255101814058,
             eventTime=24.476530399659865,receivedAt=24.420335039608226,
             plays=1,active=True,decision="accepted",distance=13.94006633758545)
    m = dict(actor=21,previous=1,current=2,sequence=1,before=1,after=0,starts=1,
             time=24.520847638249442,realtime=19.36098840181406)
    assert abs(live_age(r,m)-.0937333)<1e-7
    reject("start after local mute",live_age,dict(r,realtime=m["realtime"]+.001),m)
    reject("changed actor",live_age,dict(r,actor=20),m)
    reject("natural expiry",live_age,r,dict(m,realtime=r["realtime"]+.51))


def example():
    # Reformat solo frames into a synthetic two-role schema. Distinct realtime
    # origin to exercise clock separation. Do not write any report to disk.
    folder = PREVIEW/"CoverAudioChecks/20261214-084904-925-UTC"
    with (folder/"trace.tsv").open(encoding="utf-8-sig") as f:
        trace = list(csv.DictReader(f,delimiter="\t"))
    marks = {r["mark"]:r for r in trace}
    start,mute,hide,end = marks["start"],marks["mute"],marks["hide"],trace[-1]
    common = dict(schema="cover-audio-v1",run="synthetic-solo-replay",host=3,client=4,actor=7,
                  species="Iguanodon",cover="Tree",rested=False,complete=True,error="",
                  started=float(trace[0]["network"]),hideStart=float(hide["hideStart"]),
                  observedHide=float(hide["network"]),ended=float(end["network"]),
                  hideRealtime=float(hide["realtime"]),endRealtime=float(end["realtime"]),
                  flagLost=0,flagLostRealtime=0,
                  quietFrames=len(trace)-trace.index(mute)-1,quietViolations=0)
    identity = dict(actor=7,species="Iguanodon",contact=2,sequence=1,eventTime=float(start["network"]))
    event = dict(identity,epoch=1,mode="Ecology",ordinary=True,grounded=True,phaseCrossing=True,
                 gait="walk",**dict.fromkeys(BLOCKERS,False))
    host = dict(common,role="host",events=[event],sends=1,approach=float(mute["network"]),
                mode=mute["mode"],hideMode=hide["mode"],goal=True,groundedHide=True)
    receipt = dict(identity,localEpoch=1,decision="accepted",active=True,distance=float(start["distance"]),
                   plays=1,clip=start["clip"],cursor=int(start["cursor"]),realtime=100+float(start["realtime"]),
                   receivedAt=identity["eventTime"],playedAt=identity["eventTime"])
    edge = dict(actor=7,sequence=1,previous=1,current=2,before=1,after=0,starts=1,
                time=host["approach"],realtime=100+float(mute["realtime"]),
                cursorBefore=int(trace[trace.index(mute)-1]["cursor"]),cursorAfter=int(mute["cursor"]))
    guest = dict(common,role="client",receipts=[receipt],plays=1,received=1,mute=edge,
                 rate=48000,hideCursor=int(hide["cursor"]),endCursor=int(end["cursor"]),
                 dspBefore=float(trace[trace.index(mute)-1]["dsp"]),dspAfter=float(mute["dsp"]),
                 hideRealtime=100+float(hide["realtime"]),endRealtime=100+float(end["realtime"]))
    return host,guest,folder


def boundaries(host,guest,signal):
    for peer,minimum in ((host,4.),(guest,3.9)):
        def pair(**changes):
            updated = dict(peer,**changes)
            return (updated,guest,signal) if peer is host else (host,updated,signal)
        role = peer["role"]
        limit = peer["hideStart"]+minimum
        local = peer["endRealtime"]-(peer["ended"]-limit)
        raw = validate(*pair(flagLost=limit,flagLostRealtime=local))["flagLoss"][role]
        assert raw["flagLost"]==limit and raw["flagLostRealtime"]==local
        assert abs(raw["earlyMs"]-1000*(4-minimum))<1e-7
        validate(*pair(flagLost=peer["ended"],flagLostRealtime=peer["endRealtime"]))
        reject(role+" below boundary",validate,*pair(flagLost=math.nextafter(limit,0.),flagLostRealtime=local))
        reject(role+" beyond trace",validate,*pair(flagLost=peer["ended"]+.001,flagLostRealtime=local))
        reject(role+" missing local clock",validate,*pair(flagLost=limit))
        reject(role+" missing network clock",validate,*pair(flagLostRealtime=local))
        reject(role+" reversed clock",validate,*pair(flagLost=limit,flagLostRealtime=peer["hideRealtime"]))
        reject(role+" short quiet",validate,*pair(ended=peer["hideStart"]+3.999))
        missing = dict(peer)
        del missing["flagLost"]
        reject(role+" absent raw field",validate,missing if peer is host else host,
               guest if peer is host else missing,signal)
    early = dict(guest,flagLost=guest["hideStart"]+3.9,flagLostRealtime=guest["endRealtime"]-.1)
    for k,v in (("quietViolations",1),("plays",2),("actor",8),("ended",guest["hideStart"]+3.95)):
        reject("early loss with "+k,validate,host,dict(early,**{k:v}),signal)
    reject("DSP reversed",validate,host,dict(guest,dspAfter=guest["dspBefore"]-.01),signal)
    print("PASS raw host +4 and buffered guest +3.9 boundaries, complete quiet and DSP checks")


def main():
    recorded_rest()
    host,guest,folder = example()
    signal = measure(*stereo(folder/"listener.wav"))
    boundaries(host,guest,signal)
    for offset,expected in [(0,"within"),(-480,"after"),(480,"before")]:
        g = deepcopy(guest)
        for k in ("cursorBefore","cursorAfter"):
            g["mute"][k]+=offset
        result = validate(host,g,signal)
        assert result["tailClass"]==expected
        print("PASS synthetic guest timeline",expected,result["relativeToMuteMs"])
    for key,value in [("actor",20),("cursor",0),("plays",0),("clip","Iguanodon_walk_1"),
                      ("localEpoch",2),("realtime",guest["mute"]["realtime"])]:
        reject(key,validate,host,dict(guest,receipts=[dict(guest["receipts"][0],**{key:value})]),signal)
    for key,value in [("rested",True),("mode","Watch"),("cover","Fog"),("goal",False),
                      ("run","other"),("groundedHide",False),("quietViolations",1)]:
        reject(key,validate,dict(host,**{key:value}),guest,signal)
    for key,value in [("plays",2),("quietViolations",1),("hideCursor",100),
                      ("ended",host["hideStart"]+3.9),("mute",dict(guest["mute"],after=1))]:
        reject(key,validate,host,dict(guest,**{key:value}),signal)
    reject("send during cover",validate,dict(host,events=[dict(host["events"][0],eventTime=host["approach"])]),
           guest,signal)
    reject("two real starts",measure,*stereo(PREVIEW/"CoverAudioControl/20261214-084853-494-UTC/listener.wav"))
    print("PASS offline controls only. No guest cover capture supplied.")


if __name__=="__main__":
    main()
