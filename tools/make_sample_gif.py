"""同梱するサンプルGIF(自作の丸いキャラクターが弾むアニメ)を生成する。標準ライブラリのみ。"""
import struct
from pathlib import Path

SIZE, FRAMES, DELAY_CS = 48, 8, 8
CLEAR, END = 256, 257
PALETTE = [(0, 0, 0), (255, 170, 40), (120, 60, 0), (255, 255, 255)]  # 0は透明


def frame(i):
    lift = [0, 4, 7, 9, 7, 4, 0, -2][i]
    ry = 13 if lift < 0 else 16
    rx = 19 if lift < 0 else 16
    cx, cy = SIZE / 2, SIZE - 2 - ry - max(lift, 0)
    pixels = []
    for y in range(SIZE):
        for x in range(SIZE):
            px, py = x + 0.5, y + 0.5
            d = ((px - cx) / rx) ** 2 + ((py - cy) / ry) ** 2
            color = 0 if d > 1 else (2 if d > 0.76 else 1)
            for ex in (cx - 6, cx + 6):
                if (px - ex) ** 2 + (py - (cy - 3)) ** 2 <= 7:
                    color = 3 if (px - ex + 1) ** 2 + (py - (cy - 4)) ** 2 <= 1.5 else 2
            pixels.append(color)
    return pixels


def lzw(pixels):
    """圧縮せず9bit固定で書き出す(辞書が伸びる前にクリアする)。"""
    codes = []
    for start in range(0, len(pixels), 250):
        codes.append(CLEAR)
        codes.extend(pixels[start:start + 250])
    codes.append(END)
    bits, count, out = 0, 0, bytearray()
    for code in codes:
        bits |= code << count
        count += 9
        while count >= 8:
            out.append(bits & 0xFF)
            bits >>= 8
            count -= 8
    if count:
        out.append(bits)
    blocks = bytearray([8])
    for start in range(0, len(out), 255):
        chunk = out[start:start + 255]
        blocks.append(len(chunk))
        blocks += chunk
    return bytes(blocks) + b"\x00"


def main():
    data = bytearray(b"GIF89a" + struct.pack("<HHBBB", SIZE, SIZE, 0xF7, 0, 0))
    for i in range(256):
        data += bytes(PALETTE[i] if i < len(PALETTE) else (0, 0, 0))
    data += b"\x21\xFF\x0BNETSCAPE2.0\x03\x01\x00\x00\x00"
    for i in range(FRAMES):
        data += b"\x21\xF9\x04\x09" + struct.pack("<H", DELAY_CS) + b"\x00\x00"
        data += b"\x2C" + struct.pack("<HHHHB", 0, 0, SIZE, SIZE, 0)
        data += lzw(frame(i))
    data += b"\x3B"
    target = Path(__file__).resolve().parent.parent / "src" / "Caretify" / "Assets" / "sample.gif"
    target.write_bytes(bytes(data))
    print(target, len(data), "bytes")


if __name__ == "__main__":
    main()
