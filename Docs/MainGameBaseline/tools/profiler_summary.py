# 본편 성능 기준선 분석(프로파일러 켠 판): 러너가 남긴 <이름>.txt 에서 게임 루프 시간 · 묶음별 시간 · 그리기 횟수 ·
# 스크립트별 시간을 뽑아 장면별로 판들을 나란히 놓는다.
# 사용: python profiler_summary.py <txt가 있는 폴더> [결과 txt 경로] [스크립트 몇 줄(기본 25)]
# 장면은 판 이름 끝 번호의 끝자리(1 넓은 초록, 2 포자, 3 별뿌리, 4 마그마, 5 마그마 지진, 6 마을 장면 뷰 끔).
import sys, os, glob, re, statistics as st

sys.stdout.reconfigure(encoding="utf-8")
base = sys.argv[1]
out_path = sys.argv[2] if len(sys.argv) > 2 else None
top_n = int(sys.argv[3]) if len(sys.argv) > 3 else 25

SCENES = {
    "1": "넓은 초록 숲 30초",
    "2": "포자 숲 30초",
    "3": "별뿌리 숲 30초",
    "4": "마그마 숲 30초",
    "5": "마그마 숲 지진 연속 20초",
    "6": "마을 15초(장면 뷰 끔)",
}
GROUPS = ["render(PlayModeView)", "Update", "LateUpdate", "FixedUpdate", "Coroutines", "Physics2D", "Canvas", "UGUI batches", "Layout"]


def short(name):
    name = name.replace("Assembly-CSharp.dll!", "").replace(" [Invoke]", "")
    return name.lstrip(":")


runs = {}
for path in sorted(glob.glob(os.path.join(base, "*.txt"))):
    name = os.path.basename(path)[:-4]
    m = re.search(r"P(\d+)$", name)
    if not m or m.group(1)[-1] not in SCENES:
        continue
    text = open(path, encoding="utf-8", errors="replace").read()
    r = {"name": name, "scripts": {}}
    m2 = re.search(r"PlayerLoop ms mean ([\d.]+) p50 ([\d.]+) p95 ([\d.]+) p99 ([\d.]+) max ([\d.]+).*?GC B/f (\d+)", text)
    if not m2:
        continue
    r["loop"] = [float(x) for x in m2.groups()[:5]]
    r["gc"] = int(m2.group(6))
    m3 = re.search(r"setpass (\d+) drawcalls (\d+) tris (\d+)", text)
    r["render"] = [int(x) for x in m3.groups()] if m3 else [0, 0, 0]
    g = {}
    m4 = re.search(r"groups ms/f: (.*)", text)
    if m4:
        for part in m4.group(1).split("|"):
            part = part.strip()
            k, v = part.rsplit(" ", 1)
            g[k] = float(v)
    r["groups"] = g
    sec = text.split("== script items by total (Assembly-CSharp)")
    if len(sec) > 1:
        for line in sec[1].split("\n==")[0].splitlines():
            m5 = re.match(r"\s*([\d.]+) self\s+([\d.]+) calls\s+([\d.]+) ownGC\s+(\d+) maxself\s+([\d.]+)\s+(.*)", line)
            if m5:
                r["scripts"][short(m5.group(6).strip())] = float(m5.group(1))
    runs.setdefault(m.group(1)[-1], []).append(r)

lines = []
for scene in sorted(SCENES):
    rs = runs.get(scene, [])
    if not rs:
        continue
    lines.append("== " + SCENES[scene] + " (" + str(len(rs)) + "판: " + ", ".join(r["name"] for r in rs) + ")")
    loops = [r["loop"][0] for r in rs]
    lines.append("  게임 루프(PlayerLoop) 평균 ms : " + " / ".join("%.2f" % v for v in loops) +
                 "   -> 중앙값 %.2f, 폭 %.2f" % (st.median(loops), max(loops) - min(loops)))
    lines.append("  게임 루프 중앙 · 상위5% · 상위1% : " + " / ".join("%.2f · %.2f · %.2f" % (r["loop"][1], r["loop"][2], r["loop"][3]) for r in rs))
    lines.append("  그리기(프레임당) 셰이더 전환 : " + " / ".join(str(r["render"][0]) for r in rs) +
                 " | 그리기 호출 : " + " / ".join(str(r["render"][1]) for r in rs) +
                 " | 삼각형 : " + " / ".join(str(r["render"][2]) for r in rs))
    lines.append("  할당(프레임당 바이트, 에디터 포함) : " + " / ".join(str(r["gc"]) for r in rs))
    lines.append("  묶음별 ms/프레임:")
    for k in GROUPS:
        vs = [r["groups"].get(k, 0.0) for r in rs]
        lines.append("    %-22s %s   -> 중앙값 %.3f" % (k, " / ".join("%.3f" % v for v in vs), st.median(vs)))
    names = {}
    for r in rs:
        for k, v in r["scripts"].items():
            names.setdefault(k, []).append(v)
    ranked = sorted(names.items(), key=lambda kv: -sum(kv[1]) / len(rs))[:top_n]
    lines.append("  스크립트별 ms/프레임(자식 포함, 판 평균 큰 순, 목록에 없던 판은 빈칸):")
    for k, _ in ranked:
        vs = [("%.3f" % r["scripts"][k]) if k in r["scripts"] else "  -  " for r in rs]
        lines.append("    %-64s %s" % (k[:64], " / ".join(vs)))
    lines.append("")

text = "\n".join(lines)
print(text)
if out_path:
    with open(out_path, "w", encoding="utf-8") as f:
        f.write(text + "\n")
