# Port of the weather-map shader (FS_WEATHER) and the coverage rules (lowCw / lowTop) of
# cloud-surfing by Aurelien / Lumaris, https://github.com/Aureliengmz/cloud-surfing (MIT License,
# Copyright (c) 2026 Lumaris). Used to measure the reference cloud distribution in metres.
# Results: Docs/ReferenceAnalysis/CloudSurfing-2026-12-06.

"""Numpy port of cloud-surfing FS_WEATHER + lowCw/lowTop, to measure the cloud distribution.
Usage: py -3.13 cloud_surfing_weather.py <outdir> [size]   (numpy; 1024 takes about a minute)
"""
import sys, json
import numpy as np

OUT = sys.argv[1]
N = int(sys.argv[2]) if len(sys.argv) > 2 else 1024
K1 = np.array([1597334673, 3812015801, 2798796415], dtype=np.uint64)
M32 = np.uint64(0xFFFFFFFF)


def hash33(c):
    """c: (..., 3) float, integral values (non-negative after mod). Returns (..., 3) in [-1, 1]."""
    q = c.astype(np.int64).astype(np.uint64) & M32
    q = (q * K1) & M32
    x = q[..., 0] ^ q[..., 1] ^ q[..., 2]
    q = (x[..., None] * K1) & M32
    return -1. + 2. * q.astype(np.float64) * (1. / 4294967295.)


def gmod(x, y):
    return x - y * np.floor(x / y)


def gnoise(x, f):
    p = np.floor(x); w = x - p
    u = w * w * w * (w * (w * 6. - 15.) + 10.)
    def g(o):
        o = np.array(o, dtype=np.float64)
        return hash33(gmod(p + o, f)), w - o
    vals = {}
    for o in [(0,0,0),(1,0,0),(0,1,0),(1,1,0),(0,0,1),(1,0,1),(0,1,1),(1,1,1)]:
        h, d = g(o)
        vals[o] = np.sum(h * d, axis=-1)
    va, vb, vc, vd = vals[(0,0,0)], vals[(1,0,0)], vals[(0,1,0)], vals[(1,1,0)]
    ve, vf, vg, vh = vals[(0,0,1)], vals[(1,0,1)], vals[(0,1,1)], vals[(1,1,1)]
    ux, uy, uz = u[..., 0], u[..., 1], u[..., 2]
    return (va + ux*(vb-va) + uy*(vc-va) + uz*(ve-va) + ux*uy*(va-vb-vc+vd) + uy*uz*(va-vc-ve+vg)
            + uz*ux*(va-vb-ve+vf) + ux*uy*uz*(-va+vb+vc-vd+ve-vf-vg+vh))


def worley(uv, f):
    idv = np.floor(uv); p = uv - idv; m = np.full(uv.shape[:-1], 1e4)
    for x in (-1., 0., 1.):
        for y in (-1., 0., 1.):
            for z in (-1., 0., 1.):
                o = np.array([x, y, z])
                h = hash33(gmod(idv + o, f)) * .5 + .5 + o
                d = p - h
                m = np.minimum(m, np.sum(d * d, axis=-1))
    return 1. - m


def worleyId(uv, f):
    idv = np.floor(uv); p = uv - idv
    m = np.full(uv.shape[:-1], 1e4); m2 = np.full_like(m, 1e4); hid = np.zeros_like(m)
    cx = np.zeros_like(m); cy = np.zeros_like(m)
    for x in (-1., 0., 1.):
        for y in (-1., 0., 1.):
            o = np.array([x, y, 0.])
            hh = hash33(gmod(idv + o, f))
            h = hh * .5 + .5; h[..., 2] = 0.; h = h + o
            d = np.concatenate([p[..., :2], np.zeros_like(p[..., :1])], -1) - h
            dd = np.sum(d * d, axis=-1)
            closer = dd < m
            m2 = np.where(closer, m, np.where(dd < m2, dd, m2))
            hid = np.where(closer, hh[..., 2] * .5 + .5, hid)
            cx = np.where(closer, idv[..., 0] + h[..., 0], cx)
            cy = np.where(closer, idv[..., 1] + h[..., 1], cy)
            m = np.where(closer, dd, m)
    return 1. - m, hid, np.sqrt(m2) - np.sqrt(m), cx, cy


def pfbm(p, f, octaves):
    G = 2. ** -.85; a = 1.; n = 0.; f = np.array(f, dtype=np.float64)
    for _ in range(octaves):
        n = n + a * gnoise(p * f, f); f = f * 2.; a *= G
    return n


def wfbm(p, f):
    f = np.array(f, dtype=np.float64)
    return worley(p * f, f) * .625 + worley(p * f * 2., f * 2.) * .25 + worley(p * f * 4., f * 4.) * .125


sat = lambda x: np.clip(x, 0., 1.)
def smoothstep(a, b, x):
    t = sat((x - a) / (b - a)); return t * t * (3. - 2. * t)
def remap(v, a, b, c, d): return c + (v - a) / (b - a) * (d - c)
def v3(x, y, z): return np.array([x, y, z], dtype=np.float64)


def weather(n):
    i = (np.arange(n) + .5) / n
    U, V = np.meshgrid(i, i, indexing='xy')
    uv = np.stack([U, V], -1)
    p = np.stack([U, V, np.full_like(U, .37)], -1)
    pf = pfbm(p, v3(5,5,5), 5) * .5 + .5
    pl = pfbm(p + v3(.31,.77,.1), v3(2,2,2), 4) * .5 + .5
    wl = wfbm(p + v3(.13,.4,0.), v3(12,12,12))
    R = sat((pf + (pl - pf) * .45) * .72 + wl * .28)
    R = sat((R - .5) * 1.9 + .5)
    region = smoothstep(.44, .6, pfbm(p + v3(.5,.2,.7), v3(2,2,2), 3) * .5 + .5)
    q2 = uv + .012 * np.stack([gnoise(p*24., v3(24,24,24)), gnoise(p*24. + v3(7.3,1.1,0.), v3(24,24,24))], -1)
    z0 = np.zeros_like(U)[..., None]
    wbx, wby, wbz, bcx, bcy = worleyId(np.concatenate([q2*9. + np.array([.2,.6]), z0], -1), v3(9,9,9))
    big = sat(remap(wbx, .7, 1., 0., 1.)) * (.3 + .7 * wby) * smoothstep(0., .35, wbz)
    wmx, wmy, wmz, mcx, mcy = worleyId(np.concatenate([q2*23. + np.array([.7,.1]), z0], -1), v3(23,23,23))
    mid = sat(remap(wmx, .72, 1., 0., 1.)) * (.12 + .38 * wmy * wmy) * smoothstep(0., .35, wmz) * smoothstep(.3, .55, wmy)
    Gb = big * (.5 + .5 * region); Gm = mid * smoothstep(.3, .6, pf)
    G = np.maximum(Gb, Gm)
    q3 = uv + .004 * np.stack([gnoise(p*60., v3(60,60,60)), gnoise(p*60. + v3(3.3,9.1,0.), v3(60,60,60))], -1) \
            + .006 * np.stack([gnoise(p*17., v3(17,17,17)), gnoise(p*17. + v3(5.1,2.7,0.), v3(17,17,17))], -1)
    k1 = worleyId(np.concatenate([q3*70., z0], -1), v3(70,70,70))
    k2 = worleyId(np.concatenate([q3*150. + .4, z0], -1), v3(150,150,150))
    k3 = worleyId(np.concatenate([q3*31. + .8, z0], -1), v3(31,31,31))
    e1 = smoothstep(0., .3, k1[2]); e3 = smoothstep(0., .22, k3[2])
    B = sat(.1 + .55*e3*(.65 + .35*k3[0]) + .22*(1. + (e1 - 1.)*.5)*k1[0] + .15*k2[0])
    B = B + ((pfbm(p + v3(.8,.3,.2), v3(40,40,40), 3) * .5 + .55) - B) * .3
    return dict(R=R, G=G, B=B, Gbig=Gb, Gmid=Gm, region=region, pf=pf)


def derive(w, cov):
    K0, K2, K3 = .45, .8, .9
    R, G, B = w['R'], w['G'], w['B']
    cd = sat((R - (1.02 - cov * 1.05)) * 4.5)
    top = (.06 + .1 * cd) * (K0 + (1. - K0) * B)
    cellOn = smoothstep(-.16, .2, B - 1. + cd * 1.12)
    deckOn = cellOn * K2 * (.9 + .4 * smoothstep(.3, .8, B))
    blob = sat(G * (.35 + cov * 1.3))
    At = smoothstep(.03, .5, blob) * K3
    hT2 = np.minimum(.94 * sat((blob - .03) / .85) ** .8 * (.85 + .3 * smoothstep(.2, .85, B)), .93)
    return dict(cd=cd, top=top, deckOn=deckOn, blob=blob, At=At, hT2=hT2)


def label(mask):
    """4-connected components on a torus, union-find on runs (simple BFS fallback)."""
    from collections import deque
    n = mask.shape[0]; lab = np.zeros(mask.shape, np.int32); cur = 0
    ys, xs = np.nonzero(mask)
    for y0, x0 in zip(ys, xs):
        if lab[y0, x0]: continue
        cur += 1; dq = deque([(y0, x0)]); lab[y0, x0] = cur
        while dq:
            y, x = dq.popleft()
            for dy, dx in ((1,0),(-1,0),(0,1),(0,-1)):
                yy, xx = (y + dy) % n, (x + dx) % n
                if mask[yy, xx] and not lab[yy, xx]:
                    lab[yy, xx] = cur; dq.append((yy, xx))
    return lab, cur


if __name__ == '__main__':
    import os
    os.makedirs(OUT, exist_ok=True)
    w = weather(N)
    np.savez_compressed(os.path.join(OUT, 'weather.npz'), **w)
    texel = 120000. / N
    stats = dict(size=N, texel_m=texel)
    for cov in (.32, .6, .62, .7):
        d = derive(w, cov)
        s = {}
        s['deck_area_pct_deckOn>.5'] = float((d['deckOn'] > .5).mean() * 100)
        s['deck_area_pct_deckOn>.03'] = float((d['deckOn'] > .03).mean() * 100)
        dz = d['top'][d['deckOn'] > .5] * 8000.
        s['deck_thickness_m_p10_p50_p90'] = [float(np.percentile(dz, q)) for q in (10, 50, 90)] if dz.size else None
        tower = d['At'] > .3
        s['tower_area_pct_At>.3'] = float(tower.mean() * 100)
        lab, ncomp = label(tower)
        comps = []
        for c in range(1, ncomp + 1):
            m = lab == c
            area = m.sum() * texel * texel
            if area < (4 * texel) ** 2: continue
            ys, xs = np.nonzero(m)
            hmax = float(d['hT2'][m].max() * 8000.)
            comps.append(dict(diam_km=float(2 * np.sqrt(area / np.pi) / 1000.), height_km=hmax / 1000.,
                              cx=float(xs.mean() * texel), cy=float(ys.mean() * texel)))
        s['tower_complexes'] = len(comps)
        if comps:
            dia = np.array([c['diam_km'] for c in comps]); hh = np.array([c['height_km'] for c in comps])
            s['tower_diam_km_p10_p50_p90'] = [float(np.percentile(dia, q)) for q in (10, 50, 90)]
            s['tower_height_km_p10_p50_p90_max'] = [float(np.percentile(hh, q)) for q in (10, 50, 90)] + [float(hh.max())]
            pts = np.array([[c['cx'], c['cy']] for c in comps])
            nn = []
            for i, a in enumerate(pts):
                dd = np.abs(pts - a); dd = np.minimum(dd, 120000. - dd); dist = np.sqrt((dd ** 2).sum(1)); dist[i] = 1e12
                nn.append(dist.min() / 1000.)
            s['tower_nearest_km_p10_p50_p90'] = [float(np.percentile(nn, q)) for q in (10, 50, 90)]
            s['tower_density_per_100km2'] = float(len(comps) / 144. )
        stats['cov_%.2f' % cov] = s
        np.savez_compressed(os.path.join(OUT, 'derived_%.2f.npz' % cov), **d)
    with open(os.path.join(OUT, 'stats.json'), 'w') as f:
        json.dump(stats, f, indent=1)
    print(json.dumps(stats, indent=1))
