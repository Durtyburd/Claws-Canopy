"""Synthetic in-memory stereo controls using the real canopy and Rex contacts."""
from test_dino_mix import mix
from verify_rex_direction import advantage, check_side, geometry, matched


def reject(fn,*args):
    try:
        fn(*args)
    except ValueError:
        return
    raise AssertionError("Unexpected acceptance: "+fn.__name__)


def main():
    reject(advantage,0,0,1)
    assert advantage(1,0,-1)==120 and advantage(1,0,1)==-120
    assert advantage(1,1,1)==0
    routes = []
    for side in (-1,1):
        gains = [(.65,0),(.55,.04),(.48,.12)]
        ears,rows = mix(gains if side==-1 else [pair[::-1] for pair in gains])
        poses = [[n+1,side,-109,2,94,-109,2,102+n,-side,0,0,0,0,side,side] for n in range(3)]
        routes.append(check_side(ears,48000,rows,poses,side))
        for field in (1,8,13,14):
            bad = [p.copy() for p in poses]
            bad[1][field] *= -1
            reject(geometry,rows,bad,side)
    matched(*routes)
    routes[1][1][1][2] += .6
    reject(matched,*routes)
    print("PASS geometry, matched stereo, pose corruption, route mismatch and zero bounds")


if __name__=="__main__":
    main()
