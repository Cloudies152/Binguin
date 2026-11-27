# -*- coding: utf-8 -*-
"""
音游谱面生成器
============================================================
输入：一段音频
输出：
  1. 截取后的音频（放 Mod 的 Sounds/Arcade/）
  2. 谱面 XML（Def，Class="Binguin.Feature.Arcade.RhythmChartDef, Binguin"）

做法：
  · 估计 BPM（自相关）
  · 谱通量 onset 检测
  · 对齐到 1/8 拍网格
  · 按频谱质心分到 4 条轨道（低→0，高→3）
  · 限制密度：同一轨道 >= 0.12 秒，整体 <= 5 音符/秒
"""
import json
import sys
from pathlib import Path

import numpy as np
import soundfile as sf
import lameenc

SR = 44100
SRC = r"W:\dsh\zengbing\音乐\02_样曲存档\Binguin_BossBattle.mp3"
OUT_AUDIO = r"W:\dsh\zengbing\Binguin_开发版\Sounds\Arcade\Binguin_RhythmBoss.mp3"
OUT_XML = r"W:\dsh\zengbing\Binguin_开发版\Defs\Features\Arcade\RhythmChart_Boss.xml"
OUT_JSON = r"W:\dsh\zengbing\Tools\_rhythm_chart.json"

START = 2.0      # 跳过开头的警报
DURATION = 100.0 # 截半（原曲 199 秒）
HOP = 512
WIN = 2048


def load(path):
    x, sr = sf.read(path, always_2d=True, dtype="float32")
    if sr != SR:
        n = int(len(x) * SR / sr)
        idx = np.linspace(0, len(x) - 1, n)
        x = np.stack([np.interp(idx, np.arange(len(x)), x[:, c]) for c in range(x.shape[1])], axis=1)
    return x.astype(np.float32)


def cut(x, start, dur):
    a = int(start * SR)
    b = min(len(x), int((start + dur) * SR))
    seg = x[a:b].copy()
    # 首尾 0.5 秒淡入淡出
    f = int(0.5 * SR)
    if len(seg) > 2 * f:
        seg[:f] *= np.linspace(0, 1, f)[:, None]
        seg[-f:] *= np.linspace(1, 0, f)[:, None]
    return seg


def encode_mp3(path, data):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    pcm = (np.clip(data, -1, 1) * 32767).astype(np.int16)
    enc = lameenc.Encoder()
    enc.set_bit_rate(192)
    enc.set_in_sample_rate(SR)
    enc.set_channels(2)
    enc.set_quality(2)
    with open(path, "wb") as f:
        f.write(bytes(enc.encode(pcm.tobytes()) + enc.flush()))


def detect_bpm(mono):
    env = np.array([np.abs(np.fft.rfft(mono[i:i + WIN])).sum()
                    for i in range(0, min(len(mono), 40 * SR) - WIN, HOP)], np.float32)
    env = np.maximum(0, np.diff(env))
    env /= env.max() + 1e-9
    ac = np.correlate(env, env, mode="full")[len(env) - 1:]
    ac /= ac[0] + 1e-9
    fps = SR / HOP
    lo, hi = int(0.25 * fps), int(1.2 * fps)
    peak = lo + int(np.argmax(ac[lo:hi]))
    bpm = 60.0 / (peak / fps)
    # 规整到常见区间 70~200
    while bpm < 70:
        bpm *= 2
    while bpm > 200:
        bpm /= 2
    return bpm


def onsets(mono):
    """谱通量 + 峰值选取，返回 [(time, strength, centroid_hz)]"""
    n = len(mono)
    frames = range(0, n - WIN, HOP)
    freqs = np.fft.rfftfreq(WIN, 1 / SR)
    band = (freqs >= 60) & (freqs <= 8000)
    prev = None
    vals = []
    for i in frames:
        spec = np.abs(np.fft.rfft(mono[i:i + WIN] * np.hanning(WIN)))
        mag = spec[band]
        if prev is None:
            prev = mag
            continue
        flux = np.maximum(0, mag - prev)
        prev = mag
        strength = float(flux.sum())
        if mag.sum() > 1e-6:
            centroid = float((freqs[band] * mag).sum() / mag.sum())
        else:
            centroid = 500.0
        vals.append((i / SR, strength, centroid))
    arr = np.array([v[1] for v in vals])
    if arr.max() <= 0:
        return []
    thr = np.percentile(arr, 82)
    out = []
    last_t = -1.0
    for t, s, c in vals:
        if s < thr:
            continue
        if t - last_t < 0.09:      # 最小间隔
            continue
        out.append((t, s, c))
        last_t = t
    return out


def lane_of(centroid, cent_min=300.0, cent_max=3000.0):
    """按该曲自身频谱质心范围做相对分档，避免整首挤在一个轨道"""
    if cent_max - cent_min < 1e-6:
        return 1
    t = (centroid - cent_min) / (cent_max - cent_min)
    t = max(0.0, min(0.999, t))
    return int(t * 4)


def build_chart(mono):
    bpm = detect_bpm(mono)
    grid = 60.0 / bpm / 2.0          # 1/8 拍
    raw = onsets(mono)
    if not raw:
        return bpm, grid, []
    # 按频谱质心排名分 4 档（保证四条轨道数量均衡）
    n_raw = len(raw)
    order = sorted(range(n_raw), key=lambda i: raw[i][2])
    lane_of_idx = [0] * n_raw
    for rank, idx in enumerate(order):
        lane_of_idx[idx] = min(3, rank * 4 // max(1, n_raw))
    notes = []
    used = set()
    for idx, (t, s, c) in enumerate(raw):
        lane = lane_of_idx[idx]
        q = round(t / grid) * grid
        key = (round(q, 3), lane)
        if key in used:
            continue
        # 同轨道最小间隔
        if any(abs(q - n[0]) < 0.11 and n[1] == key[1] for n in notes):
            continue
        used.add(key)
        notes.append((q, lane, s))
    # 密度限制：1 秒内最多 5 个
    notes.sort(key=lambda v: v[0])
    filtered = []
    for t, lane, s in notes:
        recent = [n for n in filtered if t - n[0] < 1.0]
        if len(recent) >= 5:
            continue
        filtered.append((t, lane, s))
    return bpm, grid, filtered


def add_specials(notes, grid):
    """把一部分普通音符转成长音符(1)和连击音符(2)，并删掉同轨冲突的普通音符。

      返回 [(t, lane, type, param)]
      长音符：每 27 个取一个，持续 0.8~1.6 秒
      连击音符：每 31 个取一个，需要 5~7 次敲击
    """
    items = [{"t": t, "lane": lane, "type": 0, "param": 0.0} for t, lane, s in notes]
    keep = [True] * len(items)

    for i, it in enumerate(items):
        if i % 27 == 7:
            dur = 0.8 + (i % 3) * 0.4
            end = it["t"] + dur
            for j in range(i + 1, len(items)):
                if items[j]["lane"] != it["lane"]:
                    continue
                if items[j]["t"] < end + 0.22:
                    keep[j] = False
                else:
                    break
            it["type"] = 1
            it["param"] = dur
        elif i % 31 == 15:
            count = 4 + (i % 3)
            span = count * 0.25
            for j in range(i + 1, len(items)):
                if items[j]["lane"] != it["lane"]:
                    continue
                if items[j]["t"] < it["t"] + span + 0.25:
                    keep[j] = False
                else:
                    break
            it["type"] = 2
            it["param"] = float(count)

    return [(it["t"], it["lane"], it["type"], it["param"])
            for i, it in enumerate(items) if keep[i]]


def variant_easy(notes):
    """简单：删掉约一半普通音符，特殊音符也只留 1/3"""
    out = []
    for i, (t, lane, typ, param) in enumerate(notes):
        if typ == 0:
            if i % 2 == 0:
                out.append((t, lane, typ, param))
        else:
            if i % 3 == 0:
                out.append((t, lane, typ, param))
    return out


def variant_hard(notes, grid):
    """困难：在相邻普通音符的间隔里补一个反拍音符"""
    out = list(notes)
    for i in range(len(notes) - 1):
        t, lane, typ, param = notes[i]
        t2 = notes[i + 1][0]
        if typ != 0 or notes[i + 1][2] != 0:
            continue
        gap = t2 - t
        if not (0.30 < gap < 0.80):
            continue
        mid = round(((t + t2) / 2.0) / grid) * grid
        if mid - t < 0.13 or t2 - mid < 0.13:
            continue
        out.append((mid, (lane + 2) % 4, 0, 0.0))
    out.sort(key=lambda v: v[0])
    return out


def chart_level(notes, duration):
    """难度等级 1~15：按音符密度 + 特殊音符比例估算"""
    if duration <= 0 or not notes:
        return 1
    nps = len(notes) / float(duration)
    specials = sum(1 for n in notes if n[2] != 0)
    ratio = specials / float(len(notes))
    return max(1, min(15, int(round(nps * 2.0 + ratio * 3.0))))


def write_chart(defname, label, bpm, duration, notes, out_path, comment):
    level = chart_level(notes, duration)
    payload = ";".join("%.3f:%d:%d:%s" % (t, lane, typ, ("%g" % param))
                       for t, lane, typ, param in notes)
    xml = """<?xml version="1.0" encoding="utf-8"?>
<!--
  音游谱面：%s
  %s
  音符格式：time:lane:type:param;...  lane 0=D 1=F 2=J 3=K
  type 0=普通 1=长音符(param=秒) 2=连击音符(param=次数)
-->
<Defs>
  <Def Class="Binguin.Feature.Arcade.RhythmChartDef, Binguin">
    <defName>%s</defName>
    <label>%s</label>
    <audioPath>Arcade/Binguin_RhythmBoss</audioPath>
    <bpm>%.3f</bpm>
    <offset>0</offset>
    <duration>%.2f</duration>
    <level>%d</level>
    <noteData>%s</noteData>
  </Def>
</Defs>
""" % (label, comment, defname, label, bpm, duration, level, payload)
    Path(out_path).write_text(xml, encoding="utf-8", newline="")
    return len(notes)


def main():
    x = load(SRC)
    seg = cut(x, START, DURATION)
    encode_mp3(OUT_AUDIO, seg)
    mono = seg.mean(axis=1)
    bpm, grid, notes = build_chart(mono)
    notes = add_specials(notes, grid)
    holds = sum(1 for n in notes if n[2] == 1)
    rolls = sum(1 for n in notes if n[2] == 2)
    print("BPM %.1f | 网格 %.3f 秒 | 音符 %d 个（长 %d / 连击 %d）| 时长 %.1f 秒"
          % (bpm, grid, len(notes), holds, rolls, DURATION))

    # 紧凑编码：t:lane;t:lane;...
    easy = variant_easy(notes)
    hard = variant_hard(notes, grid)
    n_easy = write_chart("Binguin_RhythmChart_Boss_Easy", "冰鹅族 Boss 战（简单）", bpm, DURATION,
                         easy, OUT_XML, "简单难度：稀疏版，适合熟悉节奏")
    n_norm = write_chart("Binguin_RhythmChart_Boss_Normal", "冰鹅族 Boss 战（普通）", bpm, DURATION,
                         notes, OUT_XML.replace(".xml", "_Normal.xml"), "普通难度：主谱面")
    n_hard = write_chart("Binguin_RhythmChart_Boss_Hard", "冰鹅族 Boss 战（困难）", bpm, DURATION,
                         hard, OUT_XML.replace(".xml", "_Hard.xml"), "困难难度：补了反拍音符")
    print("三档谱面：简单 %d(lv%d) / 普通 %d(lv%d) / 困难 %d(lv%d)" % (
        n_easy, chart_level(easy, DURATION),
        n_norm, chart_level(notes, DURATION),
        n_hard, chart_level(hard, DURATION)))
    Path(OUT_JSON).write_text(json.dumps(
        {"bpm": bpm, "grid": grid,
         "notes": [[round(t, 3), lane, typ, param] for t, lane, typ, param in notes]},
        ensure_ascii=False), encoding="utf-8")
    print("音频:", OUT_AUDIO)
    print("谱面:", OUT_XML)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="ignore")
    main()
