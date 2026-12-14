"""Synthetic trace tests only. No player process or audio output."""
import unittest

from guest_cover_pair import host_echo, trace


def fixture(host=False):
    data = dict(role="host" if host else "client", actor=20, plays=1, received=1, sends=int(host),
                events=[{}] if host else [], receipts=[dict(actor=20, sequence=1)],
                mute=dict(realtime=1.5, actor=20, sequence=1, previous=1, current=2, before=1, after=0, starts=1),
                quietFrames=6, hideStart=3., observedHide=3., hideRealtime=3., hideCursor=0 if host else 300,
                ended=7., endRealtime=7., endCursor=0 if host else 700, flagLost=7., flagLostRealtime=7.)
    frames = [dict(frame=i, actor=20, realtime=i, network=i, dsp=i, cursor=0 if host else i*100,
                   groundedGuest=1 if host else -1, steps=0, guestX=0, guestY=1, guestZ=0, earX=0, earY=2,
                   earZ=0, forwardX=0, forwardY=0, forwardZ=1, plays=int(i>0), receipts=int(i>0),
                   sends=int(host and i>0), active=int(i==1), goal="True", mode="TreeApproach" if i<3 else "TreeHide",
                   epoch=1 if i<2 else 2, hiding=str(3<=i<7), hideStart=3 if 3<=i<7 else 0)
              for i in range(8)]
    return data, frames


class Trace(unittest.TestCase):
    def test_complete(self):
        for host in (True, False):
            trace(*fixture(host))

    def test_invalid(self):
        for field, value in (("actor", 25), ("plays", 2), ("receipts", 2), ("active", 1),
                             ("epoch", 3), ("hideStart", 4), ("frame", 9), ("steps", 1),
                             ("earZ", 1), ("guestZ", 1), ("hiding", "False")):
            with self.subTest(field=field):
                data, frames = fixture()
                frames[4][field] = value
                with self.assertRaises(ValueError):
                    trace(data, frames)

    def test_epoch_is_not_flag_loss(self):
        data, frames = fixture()
        frames[-1].update(epoch=3, hiding="True", hideStart=3)
        with self.assertRaisesRegex(ValueError, "marker"):
            trace(data, frames)
        data.update(flagLost=0, flagLostRealtime=0)
        trace(data, frames)

    def test_early_guest_clear(self):
        data, frames = fixture()
        frames[6].update(network=6.94, realtime=6.94, hiding="False", hideStart=0)
        data.update(flagLost=6.94, flagLostRealtime=6.94)
        trace(data, frames)
        frames[7].update(hiding="True", hideStart=3)
        with self.assertRaisesRegex(ValueError, "restarted"):
            trace(data, frames)

    def test_buffered_guest_resume_requires_flag_loss_and_silence(self):
        for change in ({}, {"hiding":"True", "hideStart":3}, {"epoch":4}, {"active":1},
                       {"network":6.899}, {"plays":2, "receipts":2}):
            data, frames = fixture()
            frames[6].update(network=6.94, realtime=6.94, hiding="False", hideStart=0, epoch=3)
            frames[6].update(change)
            frames[7].update(epoch=3)
            data.update(flagLost=frames[6]["network"], flagLostRealtime=6.94)
            if change:
                with self.assertRaises(ValueError):
                    trace(data, frames)
            else:
                trace(data, frames)

    def test_missing_end_and_restart(self):
        for host in (True, False):
            for replacement in (None, dict(plays=2, receipts=2), dict(active=1), dict(epoch=4),
                                dict(network=6.9999999), dict(cursor=999), dict(realtime=7.2)):
                data, frames = fixture(host)
                if replacement is None:
                    frames.pop()
                    data.update(quietFrames=5, flagLost=0, flagLostRealtime=0)
                else:
                    frames[-1].update(replacement)
                with self.subTest(host=host, replacement=replacement), self.assertRaises(ValueError):
                    trace(data, frames)

    def test_truncated_after_buffered_clear(self):
        data, frames = fixture()
        frames.pop()
        frames[-1].update(epoch=3, network=6.961, realtime=6.961, hiding="False", hideStart=0)
        data.update(flagLost=6.961, flagLostRealtime=6.961, quietFrames=5,
                    ended=6.961, endRealtime=6.961, endCursor=600)
        with self.assertRaisesRegex(ValueError, "incomplete hold"):
            trace(data, frames)

    def test_echo(self):
        data, _ = fixture(True)
        event = dict(actor=20, species="Iguanodon", sequence=1, eventTime=1.3, contact=2)
        echo = dict(event, clip="Iguanodon_walk_2", active=True, plays=1, decision="accepted",
                    receivedAt=1.3, playedAt=1.3, localEpoch=1, realtime=1.31, distance=20)
        data.update(events=[event], receipts=[echo])
        host_echo(data)
        for key, value in dict(actor=21, sequence=2, contact=1, eventTime=1.31, plays=2,
                               clip="Iguanodon_walk_1", realtime=1.6).items():
            data["receipts"] = [dict(echo, **{key: value})]
            with self.subTest(key=key), self.assertRaises(ValueError):
                host_echo(data)

    def test_host_path(self):
        data, frames = fixture(True)
        frames[0].update(sends=1)
        trace(data, frames)
        for field, value in (("goal", "False"), ("mode", "Ecology"), ("groundedGuest", 0)):
            data, frames = fixture(True)
            frames[3][field] = value
            with self.assertRaises(ValueError):
                trace(data, frames)


if __name__ == "__main__":
    unittest.main()
