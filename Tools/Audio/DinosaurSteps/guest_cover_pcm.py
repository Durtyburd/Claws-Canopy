"""Offline guest listener analysis. No capture, playback, writes or network access."""
from math import isfinite

from verify_cover_audio import identify, ratio, require, tail


def live_age(receipt, change):
    """Compare guest monotonic clocks only. NetworkTime age is a separate veto."""
    require(receipt["actor"] == change["actor"] and receipt["sequence"] == change["sequence"],
            "Wrong owner or stopped sequence")
    require(receipt["plays"] == 1 and receipt["active"] is True and receipt["decision"] == "accepted",
            "Receipt is not a live start")
    require(receipt["localEpoch"] == change["previous"] == 1 and change["current"] == 2,
            "Wrong guest epoch")
    require(change["before"] == 1 and change["after"] == 0 and change["starts"] == 1,
            "Missing live cancellation")
    age = change["realtime"]-receipt["realtime"]
    require(0 < age < .5, "Guest did not start before mute or natural expiry possible")
    require(-.1 <= receipt["receivedAt"]-receipt["eventTime"] <= .25, "Outside RPC age budget")
    require(0 < receipt["distance"] < 30, "Guest listener out of range")
    return age


def measure(ears,rate):
    require(len(ears)==2 and len(ears[0])==len(ears[1]) and rate in (24000,44100,48000),
            "Expected stereo listener PCM")
    clock,hits = identify(ears,rate,interrupted=True)
    require(len(hits)==1, f"Expected one audible contact, found {len(hits)}")
    require(isfinite(hits[0][0]) and hits[0][2]>.98, "Uncertain stereo fit")
    return (hits[0][1],len(ears[0]),rate,*tail(ears,rate,clock,hits[0]))


def classify(measurement,clip,start_cursor,mute_lo,mute_hi,hide_cursor):
    key,frames,rate,onset,cutoff,predicted,residual = measurement
    require(key==clip,"Wrong guest take")
    require(all(type(x) is int for x in (start_cursor,mute_lo,mute_hi,hide_cursor))
            and 0<=start_cursor<=mute_lo<=mute_hi<=hide_cursor<frames,
            "Invalid guest sample ordering")
    require(abs(start_cursor-onset)<=.20*rate,"Onset inconsistent with guest start")
    require(onset<mute_lo,"No confirmed pre-mute PCM onset")
    require(mute_hi-onset<len(predicted),"Voice expired before cursor evidence")
    end = onset+cutoff
    require(end<hide_cursor,"Original contact may overlap guest hide")
    i = mute_hi-onset
    # Positive lower bound means old audio remains beyond the first post-hook
    # cursor. Do not turn it into a new receipt or a second onset.
    return dict(clip=key, onsetFrame=onset, bestCutoffFrame=end,
                detectableMs=1000*cutoff/rate,
                relativeToMuteMs=[1000*(end-k)/rate for k in (mute_hi,mute_lo)],
                afterMuteVsPredictedDb=ratio(sum(residual[i:]),sum(predicted[i:])),
                afterMuteVsFirst50msDb=ratio(sum(residual[i:]),sum(residual[:round(.05*rate)])),
                tailClass="after" if end>mute_hi else "before" if end<mute_lo else "within")
