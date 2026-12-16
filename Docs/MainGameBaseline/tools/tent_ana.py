import csv, glob, os, statistics as st, sys
# 단계별(배율 구역 0 = 1배, 1 = 축소) 프레임 시간 · 캔버스 단계 · UI 배치 갱신 · 그래픽 재구성 대기열 · 게임 그리기 평균.
# 단계 시작 0.5초는 뺀다. 판마다 평균을 내고 판들의 평균과 판별 값을 적는다.
os.chdir(os.path.dirname(os.path.abspath(__file__)))
pat = sys.argv[1] if len(sys.argv) > 1 else 'tent_t*.csv'
runs = {}
for fn in sorted(glob.glob(pat)):
    r = list(csv.DictReader(open(fn)))
    start = {}
    for x in r:
        if x['phase'] != '-' and x['phase'] not in start: start[x['phase']] = float(x['t'])
    per = {}
    for x in r:
        ph = x['phase']
        if ph == '-' or float(x['t']) < start[ph] + 0.5 or float(x['whole']) > 100: continue
        per.setdefault(ph, []).append(x)
    runs[fn] = per
cols = ['whole', 'canvas', 'pre', 'q']
phs = [z + c for z in '01' for c in 'IDFSPQZKGR']
for ph in phs:
    vals = {c: [] for c in cols}; ns = []; zchg = []; mv = []
    for fn, per in runs.items():
        xs = per.get(ph, [])
        if not xs: continue
        ns.append(len(xs))
        for c in cols: vals[c].append(st.mean(float(x[c]) for x in xs))
        # 배율이 바뀐 프레임 비율(Z)
        z = [float(x['zoom']) for x in xs]
        zchg.append(sum(1 for i in range(1, len(z)) if z[i] != z[i - 1]) / max(1, len(z) - 1))
        pp = [(float(x['px']), float(x['py'])) for x in xs]
        mv.append(sum(1 for i in range(1, len(pp)) if pp[i] != pp[i - 1]) / max(1, len(pp) - 1))
    if not ns: continue
    line = f'{ph} n {"/".join(map(str, ns))}'
    for c in cols: line += f' | {c} {st.mean(vals[c]):.3f} ({"/".join(f"{v:.2f}" for v in vals[c])})'
    line += f' | zoomchg {st.mean(zchg):.2f} | moved {st.mean(mv):.2f}'
    print(line)
