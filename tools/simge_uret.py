"""Şalter simge çalışması v2: 4 konsept x 5 palet, 256 birimlik ızgara.

Seçilen: priz + kehribar. Salter.ico: 32 px ve üstü svg("priz","kehribar"),
24 px ve altı svg("priz","kehribar",small=True); rsvg-convert ile PNG,
tools/ico_yaz.py ile ICO (256 px PNG, küçükler BMP). Uygulama içi logo Views/MainWindow.xaml'da aynı çizimin XAML hali.

Her simge: Windows 11 tarzı yumuşak kare zemin (rx 56), üstte ince ışık çizgisi,
sembol renk geçişli; 16-24 px için ayrı sadeleştirilmiş çizim (detay atılır,
çizgiler kalınlaşır).
"""

PALETTES = {
    "turkuaz": dict(name="Turkuaz", note="Uygulamanın bugünkü vurgu rengi. Teknik, sakin, ekranla uyumlu.",
                    bg1="#1E2633", bg2="#0B0F15", fg1="#6FEAF5", fg2="#18AFC4", ink="#05262C",
                    hi="#E9FDFF", led="#4CD964", edge="#FFFFFF"),
    "kehribar": dict(name="Kehribar", note="Pano ve sigorta kutularının uyarı sarısı. Sahada en tanıdık renk.",
                     bg1="#2A251B", bg2="#100E09", fg1="#FFD978", fg2="#F09A16", ink="#3A2200",
                     hi="#FFF6DC", led="#4CD964", edge="#FFFFFF"),
    "yesil": dict(name="Sinyal yeşili", note="\"Enerji var\" ışığı. Olumlu, güven veren, durum renkleriyle akraba.",
                  bg1="#18261E", bg2="#08110C", fg1="#86F2A9", fg2="#22B45A", ink="#05301A",
                  hi="#ECFFF2", led="#FFD978", edge="#FFFFFF"),
    "mavi": dict(name="Elektrik mavisi", note="Ters kurgu: renkli zemin, beyaz sembol. Görev çubuğunda en çok öne çıkan.",
                 bg1="#4C86FF", bg2="#1C44D0", fg1="#FFFFFF", fg2="#D7E3FF", ink="#1838A8",
                 hi="#FFFFFF", led="#7CF0A0", edge="#FFFFFF"),
    "grafit": dict(name="Grafit ve kırmızı", note="Açık zemin, koyu sembol, kırmızı durum ışığı. Kurumsal, ciddi.",
                   bg1="#FFFFFF", bg2="#DADDE3", fg1="#3A404B", fg2="#15181E", ink="#07090C", hole="#F2F3F5",
                   hi="#FFFFFF", led="#F0464B", edge="#FFFFFF"),
}

CONCEPTS = ["salter", "priz", "monogram", "serit"]


def _defs(p, pid):
    return (f'<defs>'
            f'<linearGradient id="{pid}b" x1="0" y1="0" x2="0" y2="1">'
            f'<stop offset="0" stop-color="{p["bg1"]}"/><stop offset="1" stop-color="{p["bg2"]}"/></linearGradient>'
            f'<linearGradient id="{pid}f" x1="0" y1="0" x2="0.35" y2="1">'
            f'<stop offset="0" stop-color="{p["fg1"]}"/><stop offset="1" stop-color="{p["fg2"]}"/></linearGradient>'
            f'<radialGradient id="{pid}g" cx="0.5" cy="0.5" r="0.5">'
            f'<stop offset="0" stop-color="{p["led"]}" stop-opacity="0.75"/><stop offset="1" stop-color="{p["led"]}" stop-opacity="0"/></radialGradient>'
            f'</defs>')


def _tile(p, pid, small):
    rx = 60 if small else 56
    light = p["bg1"].upper() == "#FFFFFF"
    edge_op = "0.9" if light else "0.14"
    out = f'<rect x="8" y="8" width="240" height="240" rx="{rx}" fill="url(#{pid}b)"/>'
    if not small:
        out += (f'<rect x="9" y="9" width="238" height="238" rx="{rx-1}" fill="none" '
                f'stroke="{p["edge"]}" stroke-opacity="{edge_op}" stroke-width="2"/>')
        if light:
            out += f'<rect x="9" y="9" width="238" height="238" rx="{rx-1}" fill="none" stroke="#000" stroke-opacity="0.10" stroke-width="2"/>'
    return out


def _salter(p, pid, small):
    if small:
        return (f'<rect x="64" y="34" width="128" height="188" rx="34" fill="url(#{pid}f)"/>'
                f'<rect x="94" y="62" width="68" height="132" rx="22" fill="{p["ink"]}"/>'
                f'<rect x="94" y="62" width="68" height="74" rx="22" fill="{p["hi"]}"/>')
    return (f'<rect x="68" y="34" width="120" height="188" rx="32" fill="url(#{pid}f)"/>'
            f'<rect x="69.5" y="35.5" width="117" height="185" rx="30.5" fill="none" stroke="#FFFFFF" stroke-opacity="0.35" stroke-width="3"/>'
            f'<rect x="96" y="60" width="64" height="116" rx="20" fill="{p["ink"]}"/>'
            f'<rect x="102" y="66" width="52" height="58" rx="15" fill="{p["hi"]}"/>'
            f'<rect x="114" y="80" width="28" height="5" rx="2.5" fill="{p["ink"]}" opacity="0.22"/>'
            f'<rect x="114" y="92" width="28" height="5" rx="2.5" fill="{p["ink"]}" opacity="0.22"/>'
            f'<rect x="114" y="104" width="28" height="5" rx="2.5" fill="{p["ink"]}" opacity="0.22"/>'
            f'<circle cx="128" cy="198" r="22" fill="url(#{pid}g)"/>'
            f'<circle cx="128" cy="198" r="9" fill="{p["led"]}"/>'
            f'<circle cx="128" cy="198" r="9" fill="none" stroke="{p["ink"]}" stroke-opacity="0.35" stroke-width="2"/>')


def _priz(p, pid, small):
    if small:
        return (f'<circle cx="128" cy="128" r="86" fill="url(#{pid}f)"/>'
                f'<circle cx="96" cy="128" r="18" fill="{H(p)}"/>'
                f'<circle cx="160" cy="128" r="18" fill="{H(p)}"/>'
                f'<rect x="110" y="34" width="36" height="30" rx="8" fill="{H(p)}"/>'
                f'<rect x="110" y="192" width="36" height="30" rx="8" fill="{H(p)}"/>')
    return (f'<circle cx="128" cy="128" r="88" fill="url(#{pid}f)"/>'
            f'<circle cx="128" cy="128" r="86.5" fill="none" stroke="#FFFFFF" stroke-opacity="0.35" stroke-width="3"/>'
            f'<circle cx="128" cy="128" r="62" fill="{p["ink"]}" opacity="0.14"/>'
            f'<circle cx="98" cy="128" r="14" fill="{H(p)}"/>'
            f'<circle cx="158" cy="128" r="14" fill="{H(p)}"/>'
            f'<rect x="114" y="40" width="28" height="22" rx="6" fill="{H(p)}"/>'
            f'<rect x="114" y="194" width="28" height="22" rx="6" fill="{H(p)}"/>'
            f'<circle cx="198" cy="58" r="26" fill="url(#{pid}g)"/>'
            f'<circle cx="198" cy="58" r="11" fill="{p["led"]}"/>')


def _monogram(p, pid, small):
    # Ş: tek kalem S + çengel yerine kıvılcım. Harf yukarı alınıp çengele yer açıldı.
    sw = 36 if small else 30
    d = ("M166 66 C158 52 144 46 128 46 C104 46 88 60 88 80 C88 102 106 109 128 114 "
         "C150 119 170 126 170 150 C170 172 152 186 128 186 C108 186 92 178 84 162")
    out = (f'<path d="{d}" fill="none" stroke="url(#{pid}f)" stroke-width="{sw}" '
           f'stroke-linecap="round" stroke-linejoin="round"/>')
    if small:
        return out + f'<rect x="114" y="206" width="28" height="22" rx="8" fill="{p["led"]}"/>'
    return out + (f'<circle cx="128" cy="220" r="26" fill="url(#{pid}g)"/>'
                  f'<path d="M138 200 L118 222 L134 222 L118 244" fill="none" stroke="{p["led"]}" '
                  f'stroke-width="10" stroke-linecap="round" stroke-linejoin="round"/>')


def _serit(p, pid, small):
    if small:
        out = f'<rect x="86" y="28" width="84" height="200" rx="26" fill="url(#{pid}f)"/>'
        for i, y in enumerate((52, 104, 156)):
            col = p["led"] if i == 1 else H(p)
            out += f'<rect x="106" y="{y}" width="44" height="40" rx="12" fill="{col}"/>'
        return out
    out = (f'<rect x="84" y="24" width="88" height="208" rx="26" fill="url(#{pid}f)"/>'
           f'<rect x="85.5" y="25.5" width="85" height="205" rx="24.5" fill="none" stroke="#FFFFFF" stroke-opacity="0.35" stroke-width="3"/>')
    for i, y in enumerate((44, 90, 136, 182)):
        if i == 1:
            out += f'<circle cx="128" cy="{y+15}" r="40" fill="url(#{pid}g)"/>'
            out += f'<rect x="106" y="{y}" width="44" height="30" rx="10" fill="{p["led"]}"/>'
        else:
            out += f'<rect x="106" y="{y}" width="44" height="30" rx="10" fill="{H(p)}"/>'
            out += f'<circle cx="119" cy="{y+15}" r="3.5" fill="{p["fg2"]}"/><circle cx="137" cy="{y+15}" r="3.5" fill="{p["fg2"]}"/>'
    return out


def H(p):
    return p.get("hole", p["ink"])


DRAW = dict(salter=_salter, priz=_priz, monogram=_monogram, serit=_serit)


def svg(concept, pal, small=False, pid=None, size=None):
    p = PALETTES[pal]
    pid = pid or f"{concept[:2]}{pal[:3]}{'s' if small else 'l'}"
    wh = f' width="{size}" height="{size}"' if size else ""
    return (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256"{wh}>'
            + _defs(p, pid) + _tile(p, pid, small) + DRAW[concept](p, pid, small) + '</svg>')


if __name__ == "__main__":
    import os, subprocess
    os.makedirs("out", exist_ok=True)
    for c in CONCEPTS:
        for k in PALETTES:
            for small in (False, True):
                name = f"out/{c}_{k}_{'k' if small else 'b'}"
                open(name + ".svg", "w").write(svg(c, k, small))
                subprocess.run(["rsvg-convert", "-w", "256", "-h", "256", name + ".svg", "-o", name + ".png"], check=True)
