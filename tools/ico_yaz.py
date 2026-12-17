"""Çok boyutlu .ico yazar: 256 px PNG, daha küçükler 32 bit BMP (DIB + AND maskesi).

Windows Gezgini ve kaynak derleyicisi küçük boyutlarda klasik BMP kareleri bekler;
Pillow'un varsayılanı (hepsi PNG) bazı yerlerde eski/genel simgeye düşer.
Kullanım: python ico_yaz.py cikti.ico 16.png 20.png ... 256.png
"""
import io, struct, sys
from PIL import Image


def dib(im):
    w, h = im.size
    px = im.convert("RGBA").tobytes("raw", "BGRA")
    rows = [px[y * w * 4:(y + 1) * w * 4] for y in range(h)][::-1]  # alttan üste
    xor = b"".join(rows)
    stride = ((w + 31) // 32) * 4
    alpha = im.convert("RGBA").getchannel("A").tobytes()
    mask = bytearray()
    for y in range(h - 1, -1, -1):
        row = bytearray(stride)
        for x in range(w):
            if alpha[y * w + x] == 0:
                row[x // 8] |= 0x80 >> (x % 8)
        mask += row
    hdr = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, len(xor) + len(mask), 0, 0, 0, 0)
    return hdr + xor + bytes(mask)


def write(path, images):
    images = sorted(images, key=lambda i: i.size[0])
    blobs = []
    for im in images:
        if im.size[0] >= 256:
            b = io.BytesIO(); im.save(b, "PNG"); blobs.append(b.getvalue())
        else:
            blobs.append(dib(im))
    out = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    for im, b in zip(images, blobs):
        w = im.size[0]
        out += struct.pack("<BBBBHHII", 0 if w >= 256 else w, 0 if w >= 256 else w, 0, 0, 1, 32, len(b), offset)
        offset += len(b)
    open(path, "wb").write(out + b"".join(blobs))


if __name__ == "__main__":
    write(sys.argv[1], [Image.open(p).convert("RGBA") for p in sys.argv[2:]])
