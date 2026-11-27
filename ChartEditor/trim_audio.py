# -*- coding: utf-8 -*-
r"""
音频裁剪工具（音游 / 演唱会都能用）
============================================================
把长音频截成一段，直接放进模组曲库。

用法：
  python trim_audio.py 输入.mp3 --start 2 --duration 90 --name 我的曲子
  python trim_audio.py 输入.mp3 --duration 60 --mono          # 单声道 22k（省内存）

参数：
  --start     从第几秒开始（默认 0）
  --duration  要保留多少秒（默认 90）
  --name      输出文件名（默认用输入文件名）
  --out       输出目录（默认 模组/Sounds/RhythmSongs）
  --mono      导出单声道 22kHz，内存占用约 1/4
  --fade      首尾淡入淡出秒数（默认 0.5）
"""
import argparse
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import numpy as np
import rhythm_chart_gen as G

DEFAULT_OUT = r"W:\dsh\zengbing\Binguin_开发版\Sounds\RhythmSongs"


def safe_name(name):
    keep = []
    for ch in name:
        keep.append(ch if ch.isalnum() or ch in "_- " else "_")
    return "".join(keep).strip() or "audio"


def to_mono_22k(seg):
    mono = seg.mean(axis=1)
    n = int(len(mono) * 22050 / 44100)
    idx = np.linspace(0, len(mono) - 1, n)
    return np.interp(idx, np.arange(len(mono)), mono).astype(np.float32), 22050


def encode_audio(path, data, sr, kbps):
    import lameenc
    if data.ndim == 1:
        ch = 1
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


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("audio")
    ap.add_argument("--start", type=float, default=0.0)
    ap.add_argument("--duration", type=float, default=90.0)
    ap.add_argument("--name", default=None)
    ap.add_argument("--out", default=DEFAULT_OUT)
    ap.add_argument("--mono", action="store_true")
    ap.add_argument("--fade", type=float, default=0.5)
    args = ap.parse_args()

    src = Path(args.audio)
    if not src.exists():
        print("找不到音频:", src)
        return 1

    x = G.load(str(src))
    total = len(x) / float(G.SR)
    start = max(0.0, min(args.start, max(0.0, total - 1.0)))
    dur = max(1.0, min(args.duration, total - start))
    print("源文件 %.1f 秒 → 截取 %.1f ~ %.1f 秒（共 %.1f 秒）"
          % (total, start, start + dur, dur))

    seg = G.cut(x, start, dur)
    if args.fade > 0:
        f = int(args.fade * G.SR)
        if len(seg) > 2 * f > 0:
            seg[:f] *= np.linspace(0, 1, f)[:, None]
            seg[-f:] *= np.linspace(1, 0, f)[:, None]

    name = safe_name(args.name or src.stem)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    out_path = out_dir / (name + ".mp3")

    if args.mono:
        data, sr = to_mono_22k(seg)
        kbps = 96
    else:
        data, sr = seg, 44100
        kbps = 192
    encode_audio(str(out_path), data, sr, kbps)

    size = out_path.stat().st_size / 1048576.0
    print("输出: %s（%.2f MB，%s）" % (out_path, size,
          "单声道 22k" if args.mono else "立体声 44.1k"))
    print("放进 Sounds/RhythmSongs/ 后重启游戏即可在音游选曲里看到。")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="ignore")
    raise SystemExit(main())
