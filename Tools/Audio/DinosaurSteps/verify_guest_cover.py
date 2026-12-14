"""One-contact guest cover sidecars. No inference from two unrelated recordings."""
import hashlib
import json
from pathlib import Path
import sys
import wave

from guest_cover_pcm import classify, live_age, measure
from verify_cover_audio import require, stereo

sys.path.insert(0,str(Path(__file__).resolve().parents[2]/"Multiplayer"))
from paired_gait_audio import emissions, identity, label, reject, rows, seconds, uint, unique


def flag_loss(peer, role):
    """Check raw paired markers. The launcher checks continuity in each frame trace."""
    lost = seconds(peer,"flagLost")
    local = seconds(peer,"flagLostRealtime")
    if lost==0:
        require(local==0,"Unpaired flag-loss realtime")
    else:
        # Only the guest's buffered network clock has an early-clear allowance.
        minimum = peer["hideStart"] + (3.9 if role=="client" else 4.0)
        require(minimum<=lost<=peer["ended"],f"Invalid {role} flag-loss time")
        require(0<local and seconds(peer,"hideRealtime")<local<=seconds(peer,"endRealtime"),
                f"Invalid {role} flag-loss realtime")
    return dict(flagLost=lost,flagLostRealtime=local,
                earlyMs=max(0.,peer["hideStart"]+4-lost)*1000 if lost else None)


def validate(host,guest,signal):
    run = label(host,"run")
    actor = uint(host,"actor",1)
    ids = (uint(host,"host",1),uint(host,"client",1),actor)
    require(len(set(ids))==3,"Peer or actor ID reused")
    losses = {}
    for peer,role in ((host,"host"),(guest,"client")):
        require(peer["schema"]=="cover-audio-v1" and peer["role"]==role and peer["run"]==run
                and peer["complete"] is True and not peer.get("error"),"Mixed or incomplete run")
        require(tuple(uint(peer,k,1) for k in ("host","client","actor"))==ids
                and peer["species"]==host["species"]=="Iguanodon","Wrong actor or species")
        require(peer["cover"]==host["cover"] in ("Tree","Fog") and peer["rested"] is False,
                "Missing same-actor cover")
        require(seconds(peer,"hideStart")==host["hideStart"] and
                seconds(peer,"started")<peer["hideStart"] and
                host["hideStart"]-(.1 if role=="client" else 0)<=seconds(peer,"observedHide")
                <=host["hideStart"]+.25 and host["hideStart"]+4<=seconds(peer,"ended"),
                "Incomplete replicated hide")
        require(uint(peer,"quietFrames",1) and uint(peer,"quietViolations")==0,"Broken quiet interval")
        losses[role] = flag_loss(peer,role)

    approach = seconds(host,"approach")
    require(host["mode"]==host["cover"]+"Approach" and host["hideMode"]==host["cover"]+"Hide"
            and host["goal"] is True and host["groundedHide"] is True
            and host["started"]<approach<host["hideStart"], "No natural approach")
    sent = emissions(host,{"approach":(approach,host["ended"])})
    require(len(sent)==1,"Expected a single ordinary host send")
    event = host["events"][0]
    require(uint(event,"epoch")==1 and event["contact"] in (1,2) and event["eventTime"]<approach,
            "Unexpected travel epoch or gait")
    receipt, = rows(guest,"receipts")
    require(identity(receipt,guest)==identity(event,host),"Unmatched guest receipt")
    require(uint(guest,"plays")==uint(guest,"received")==1,"Guest start or receipt count mismatch")
    clip = "Iguanodon_walk_"+str(event["contact"])
    require(receipt["clip"]==clip and receipt["playedAt"]==receipt["receivedAt"],"Wrong guest contact")
    mute = guest["mute"]
    for k in ("before","after","starts","previous","current"):
        uint(mute,k)
    uint(receipt,"plays")
    uint(receipt,"localEpoch")
    seconds(receipt,"playedAt")
    seconds(receipt,"distance")
    for record in (receipt,mute):
        for field in ("actor","sequence"):
            uint(record,field,1)
        seconds(record,"realtime")
    age = live_age(receipt,mute)
    dsp_before,dsp_after = seconds(guest,"dspBefore"),seconds(guest,"dspAfter")
    require(dsp_before<=dsp_after,"Reversed guest DSP observations")
    require(seconds(guest,"started")<=seconds(receipt,"receivedAt")<=seconds(mute,"time")
            <=guest["observedHide"],"Guest timeline out of order")
    require(uint(guest,"rate")==signal[2] and uint(guest,"endCursor")==signal[1],
            "Guest PCM length or rate mismatch")
    require(seconds(guest,"hideRealtime")>=mute["realtime"] and
            seconds(guest,"endRealtime")>guest["hideRealtime"],"Guest monotonic time reversed")
    require(abs((guest["ended"]-guest["observedHide"])-
                (guest["endRealtime"]-guest["hideRealtime"]))<.2,
            "Guest observation clocks diverge")
    require(abs((guest["hideRealtime"]-mute["realtime"])-
                (guest["hideCursor"]-uint(mute,"cursorAfter"))/guest["rate"])<.2 and
            abs(age-(mute["cursorAfter"]-uint(receipt,"cursor"))/guest["rate"])<.2,
            "Guest sample clock inconsistent with mute")
    require(abs((guest["endRealtime"]-guest["hideRealtime"])-
                (guest["endCursor"]-uint(guest,"hideCursor"))/guest["rate"])<.2,
            "Guest PCM does not span observed hide")
    result = classify(signal,clip,uint(receipt,"cursor"),uint(mute,"cursorBefore"),
                      uint(mute,"cursorAfter"),guest["hideCursor"])
    return dict(run=run,actor=actor,hostEventTime=event["eventTime"],hostApproach=approach,
                flagLoss=losses,dspBefore=dsp_before,dspAfter=dsp_after,
                muteBracketMs=1000*(mute["cursorAfter"]-mute["cursorBefore"])/guest["rate"],
                hostHideStart=host["hideStart"],guestHideRealtime=guest["hideRealtime"],
                guestEndRealtime=guest["endRealtime"],guestRate=guest["rate"],
                guestReceipt=receipt,guestMute=mute,guestLiveMs=1000*age,
                guestHideTime=guest["observedHide"],guestHideCursor=guest["hideCursor"],
                guestEndTime=guest["ended"],guestEndCursor=guest["endCursor"],**result)


def verify(folder):
    def read(role):
        return json.loads((folder/f"{role}.cover.json").read_text(encoding="utf-8-sig"),
                          object_pairs_hook=unique,parse_constant=reject)
    host,guest = read("host"),read("client")
    path = folder/"client.listener.wav"
    require(guest["pcmSha256"]==hashlib.sha256(path.read_bytes()).hexdigest(),"Guest PCM hash mismatch")
    return validate(host,guest,measure(*stereo(path)))


if __name__=="__main__":
    if len(sys.argv)!=2:
        sys.exit("Usage: python -B verify_guest_cover.py <paired-folder>")
    try:
        print(json.dumps(verify(Path(sys.argv[1])),indent=2,allow_nan=False))
    except (ValueError,KeyError,TypeError,IndexError,OSError,EOFError,wave.Error) as error:
        sys.exit(f"FAIL {error}")
