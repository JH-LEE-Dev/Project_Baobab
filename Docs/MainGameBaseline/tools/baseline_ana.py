# 본편 성능 기준선 분석: <이름>_frames.csv(프레임마다 한 줄, ms) 를 읽어 장면별 요약을 낸다.
# 사용: python baseline_ana.py <csv가 있는 폴더> <판 이름 머리말(예: np_nv_lift_)> [결과 txt 경로]
# 장면은 판 이름 끝의 번호 끝자리로 가른다(1 넓은 초록, 2 포자, 3 별뿌리, 4 마그마, 5 마그마 지진, 6 마을 장면 뷰 끔, 7 마을 장면 뷰 켬).
import sys, csv, os, glob, re, statistics as st

sys.stdout.reconfigure(encoding="utf-8")
base = sys.argv[1]
prefix = sys.argv[2]
out_path = sys.argv[3] if len(sys.argv) > 3 else None

SCENES = {
    "1": "넓은 초록 숲 30초",
    "2": "포자 숲 30초",
    "3": "별뿌리 숲 30초",
    "4": "마그마 숲 30초",
    "5": "마그마 숲 지진 연속 20초",
    "6": "마을 15초(장면 뷰 끔)",
    "7": "마을 15초(장면 뷰 켬)",
}


def pct(v, p):
    s = sorted(v)
    return s[min(len(s) - 1, int(len(s) * p))]


def summary(v):
    return {
        "n": len(v), "mean": sum(v) / len(v), "p50": pct(v, 0.5), "p95": pct(v, 0.95),
        "p99": pct(v, 0.99), "max": max(v),
    }


def fmt(s):
    return "평균 %6.2f | 중앙 %6.2f | 상위5%% %6.2f | 상위1%% %6.2f | 최대 %6.1f | 프레임 %d" % (
        s["mean"], s["p50"], s["p95"], s["p99"], s["max"], s["n"])


runs = {}
for path in sorted(glob.glob(os.path.join(base, prefix + "*_frames.csv"))):
    name = os.path.basename(path)[:-len("_frames.csv")]
    m = re.search(r"[A-Z](\d+)$", name)
    if not m:
        continue
    scene = m.group(1)[-1]
    if scene not in SCENES:
        continue
    ms = []
    with open(path) as f:
        r = csv.reader(f)
        next(r)
        for row in r:
            ms.append(float(row[1]))
    if not ms:
        continue
    t = 0.0
    head, tail = [], []
    for x in ms:
        (head if t < 10000.0 else tail).append(x)
        t += x
    runs.setdefault(scene, []).append((name, ms, head, tail))

lines = []
for scene in sorted(SCENES):
    rs = runs.get(scene, [])
    if not rs:
        continue
    lines.append("== " + SCENES[scene] + " (" + str(len(rs)) + "판)")
    means = []
    for name, ms, head, tail in rs:
        s = summary(ms)
        means.append(s["mean"])
        lines.append("  %-38s %s" % (name, fmt(s)))
        if scene in "1234" and head and tail:
            lines.append("  %-38s   처음 10초 %s" % ("", fmt(summary(head))))
            lines.append("  %-38s   그 뒤     %s" % ("", fmt(summary(tail))))
    if len(means) > 1:
        lines.append("  -> 판 평균의 중앙값 %.2f ms, 범위 %.2f ~ %.2f ms (폭 %.2f)" % (
            st.median(means), min(means), max(means), max(means) - min(means)))
    lines.append("")

text = "\n".join(lines)
print(text)
if out_path:
    with open(out_path, "w", encoding="utf-8") as f:
        f.write(text + "\n")
