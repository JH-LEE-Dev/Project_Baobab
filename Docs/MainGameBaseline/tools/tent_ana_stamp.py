import csv, sys, os, statistics as st
# 찍기 판(tent_<이름>.csv, 꼬리표 T) 분석: 구역(0 = 배율 1, 1 = 축소)별로
#  가만히(I) / 찍은 프레임(일반 · 마스터) / 찍는 사이 프레임 / 찍기 멈춘 뒤 꼬리의 전체 · 캔버스 · 스크립트 Update · 찍기 호출 시간.
os.chdir(os.path.dirname(os.path.abspath(__file__)))

def stats(xs, c):
    v = sorted(float(x[c]) for x in xs)
    if not v: return 'n 0'
    p = lambda q: v[min(len(v) - 1, int(len(v) * q))]
    return f'{st.mean(v):6.2f} (중앙 {p(0.5):5.2f} 95% {p(0.95):5.2f} 최대 {v[-1]:6.2f})'

for name in sys.argv[1:]:
    r = list(csv.DictReader(open(f'tent_{name}.csv')))
    print(f'=== {name} 행 {len(r)}')
    for z in '01':
        idle = [x for x in r if x['phase'] == z + 'I']
        t = [x for x in r if x['phase'] == z + 'T']
        if not idle or not t: continue
        t0 = float(idle[0]['t']); idle = [x for x in idle if float(x['t']) >= t0 + 0.5 and float(x['whole']) < 100]
        firstStamp = next((i for i, x in enumerate(t) if x['st'] != '0'), None)
        lastStamp = max((i for i, x in enumerate(t) if x['st'] != '0'), default=None)
        if firstStamp is None: print(z, '찍힌 프레임 없음'); continue
        normal = [x for x in t if x['st'] == '1']; master = [x for x in t if x['st'] == '2']
        between = [x for i, x in enumerate(t) if firstStamp < i < lastStamp and x['st'] == '0']
        tLast = float(t[lastStamp]['t'])
        tail = [x for i, x in enumerate(t) if i > lastStamp and float(x['t']) < tLast + 2.4]
        after = [x for i, x in enumerate(t) if i > lastStamp and float(x['t']) >= tLast + 2.4]
        allStamp = [x for i, x in enumerate(t) if firstStamp <= i <= lastStamp]
        print(f'-- 구역 {z} 배율 {idle[0]["zoom"]} 시야 소수부 x {float(idle[0]["px"]) * 3 % 1:.3f} y {float(idle[0]["py"]) * 3 % 1:.3f}')
        shake = [x for x in r if x['phase'] == z + 'M']
        if shake: s0 = float(shake[0]['t']); shake = [x for x in shake if s0 + 0.5 <= float(x['t']) < s0 + 3.5]
        for label, xs in (('가만히', idle), ('흔들림만', shake), ('찍은 프레임(일반)', normal), ('찍은 프레임(마스터)', master), ('찍는 사이', between), ('찍는 구간 전체', allStamp), ('멈춘 뒤 2.4초', tail), ('그 뒤', after)):
            if not xs: continue
            print(f'  {label:14s} n {len(xs):4d} | 전체 {stats(xs, "whole")} | 캔버스 {stats(xs, "canvas")} | Update {stats(xs, "upd")} | 대기열 {st.mean(float(x["q"]) for x in xs):6.1f}')
        for label, xs in (('일반', normal), ('마스터', master)):
            if xs: print(f'  찍기 호출({label}) ms {stats(xs, "stMs")}')
        # 찍은 뒤 몇 번째 프레임인지별 평균(0 = 찍은 프레임)
        since = {}; k = None
        for i, x in enumerate(t):
            if x['st'] != '0': k = 0
            elif k is not None: k += 1
            if k is not None and firstStamp <= i <= lastStamp: since.setdefault(min(k, 12), []).append(x)
        print('  찍은 뒤 프레임별 전체 / 캔버스 / Update:', ' | '.join(f'{k}: {st.mean(float(x["whole"]) for x in v):.1f}/{st.mean(float(x["canvas"]) for x in v):.1f}/{st.mean(float(x["upd"]) for x in v):.2f}' for k, v in sorted(since.items())))
