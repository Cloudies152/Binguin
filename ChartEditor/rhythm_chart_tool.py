# -*- coding: utf-8 -*-
r"""
音游谱面工具（给玩家/自己做曲用）
============================================================
用法：
  python rhythm_chart_tool.py <音频文件> [--start 0] [--duration 90] [--name 曲名] [--out 输出目录]

会做两件事：
  1. 把音频截取/转码后放进  <模组>\Sounds\RhythmSongs\<曲名>.mp3
  2. 生成同名谱面      <模组>\Sounds\RhythmSongs\<曲名>.chart.txt

之后重启游戏，在游戏机 → 音游 → 选择曲目 里就能看到。
"""
import argparse
import numpy as np
import lameenc
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import rhythm_chart_gen as G

DEFAULT_OUT = r"W:\dsh\zengbing\Binguin_开发版\Sounds\RhythmSongs"


def to_mono_22k(seg):
    """立体声 44.1k → 单声道 22.05k"""
    mono = seg.mean(axis=1)
    actual_duration = len(seg) / float(G.SR)
    n = int(len(mono) * 22050 / 44100)
    idx = np.linspace(0, len(mono) - 1, n)
    out = np.interp(idx, np.arange(len(mono)), mono).astype(np.float32)
    return out, 22050


def encode_audio(path, data, sr, kbps):
    """data 可以是 (n,2) 立体声或 (n,) 单声道"""
    if data.ndim == 1:
        ch = 1
        pcm = (np.clip(data, -1, 1) * 32767).astype(np.int16)
    else:
        ch = data.shape[1]
        pcm = (np.clip(data, -1, 1) * 32767).astype(np.int16)
    enc = lameenc.Encoder()
    enc.set_bit_rate(kbps)
    enc.set_in_sample_rate(sr)
    enc.set_channels(ch)
    enc.set_quality(2)
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    with open(path, "wb") as f:
        f.write(bytes(enc.encode(pcm.tobytes()) + enc.flush()))


def safe_name(name):
    keep = []
    for ch in name:
        keep.append(ch if ch.isalnum() or ch in "_- " else "_")
    return "".join(keep).strip() or "song"


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("audio")
    ap.add_argument("--start", type=float, default=0.0)
    ap.add_argument("--duration", type=float, default=90.0)
    ap.add_argument("--name", default=None)
    ap.add_argument("--out", default=DEFAULT_OUT)
    ap.add_argument("--mono", action="store_true", help="导出单声道 22kHz（内存占用降到约 1/4）")
    ap.add_argument("--bitrate", type=int, default=None, help="MP3 码率 kbps，默认 192（mono 时 96）")
    args = ap.parse_args()

    src = Path(args.audio)
    if not src.exists():
        print("找不到音频:", src)
        return 1
    name = args.name or src.stem
    name = safe_name(name)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)

    x = G.load(str(src))
    seg = G.cut(x, args.start, args.duration)
    audio_out = out_dir / (name + ".mp3")

    if args.mono:
        data, sr = to_mono_22k(seg)
        kbps = args.bitrate or 96
    else:
        data, sr = seg, 44100
        kbps = args.bitrate or 192
    encode_audio(str(audio_out), data, sr, kbps)
    # 谱面分析统一用 44.1k 单声道（和是否导出单声道无关，保证音符时间一致）
    mono = seg.mean(axis=1)
    actual_duration = len(seg) / float(G.SR)

    bpm, grid, notes = G.build_chart(mono)
    notes = G.add_specials(notes, grid)
    hold = sum(1 for n in notes if n[2] == 1)
    roll = sum(1 for n in notes if n[2] == 2)

    payload = ";".join("%.3f:%d:%d:%s" % (t, lane, typ, ("%g" % param))
                       for t, lane, typ, param in notes)
    chart = out_dir / (name + ".chart.txt")
    chart.write_text(
        "# 冰鹅族音游谱面（自动生成，可手动修改）\n"
        "# notes 格式：时间:轨道:类型:参数;  轨道 0=D 1=F 2=J 3=K；类型 0普通 1长音(秒) 2连击(次数)\n"
        "name=%s\nbpm=%.3f\noffset=0\nduration=%.2f\nlevel=%d\nnotes=%s\n"
        % (name, bpm, actual_duration, G.chart_level(notes, actual_duration), payload),
        encoding="utf-8", newline="")

    size_mb = audio_out.stat().st_size / 1048576.0
    print("音频: %s（%.2f MB，%s）" % (
        audio_out, size_mb, "单声道 22k" if args.mono else "立体声 44.1k"))
    print("谱面: %s" % chart)
    print("BPM %.1f | 音符 %d（长 %d / 连击 %d）| 实际时长 %.1f 秒"
          % (bpm, len(notes), hold, roll, actual_duration))
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="ignore")
    raise SystemExit(main())
