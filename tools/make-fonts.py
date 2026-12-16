"""Genera las fuentes estáticas que se incrustan en el .exe a partir de las fuentes variables
DM Sans y Bricolage Grotesque (licencia SIL Open Font License 1.1).

WinForms (GDI/GDI+) no maneja ejes variables, así que se crean instancias fijas con nombres
de familia propios ("RM ...") para no chocar con las fuentes que el usuario tenga instaladas.

Uso:  python tools/make-fonts.py <DMSans-VariableFont.ttf> <BricolageGrotesque-VariableFont.ttf>
Requiere: pip install fonttools
"""
import os
import sys

from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

OUT = os.path.join(os.path.dirname(__file__), "..", "src", "RenombradorMasivo.App", "Resources", "Fonts")

# (archivo de salida, familia, coordenadas de los ejes)
DM_SANS = [
    ("RM-DMSans-Regular.ttf", "RM DM Sans", {"wght": 400, "opsz": 14}),
    ("RM-DMSans-Medium.ttf", "RM DM Sans Medium", {"wght": 500, "opsz": 14}),
    ("RM-DMSans-SemiBold.ttf", "RM DM Sans SemiBold", {"wght": 600, "opsz": 14}),
]
BRICOLAGE = [
    ("RM-Bricolage-ExtraBold.ttf", "RM Bricolage ExtraBold", {"wght": 800, "opsz": 24, "wdth": 100}),
]


def rename(font: TTFont, family: str) -> None:
    name = font["name"]
    for rid in (16, 17, 21, 22, 25):
        name.removeNames(nameID=rid)
    postscript = family.replace(" ", "") + "-Regular"
    for rec in list(name.names):
        if rec.nameID == 1:
            rec.string = family
        elif rec.nameID == 2:
            rec.string = "Regular"
        elif rec.nameID == 3:
            rec.string = postscript
        elif rec.nameID == 4:
            rec.string = family
        elif rec.nameID == 6:
            rec.string = postscript
    # Estilo "Regular" para que GDI+ no lo confunda con negrita/cursiva.
    font["OS/2"].fsSelection = (font["OS/2"].fsSelection & ~0b1100001) | 0b1000000
    font["head"].macStyle = 0


def build(source: str, specs) -> list[str]:
    notices = []
    for filename, family, axes in specs:
        font = TTFont(source)
        axis_tags = {a.axisTag for a in font["fvar"].axes}
        coords = {k: v for k, v in axes.items() if k in axis_tags}
        static = instancer.instantiateVariableFont(font, coords)
        # Sin la tabla STAT, Windows no agrega sufijos como "14pt" o "SemiBo" al nombre de la familia.
        for tag in ("STAT", "fvar", "avar"):
            if tag in static:
                del static[tag]
        rename(static, family)
        static.save(os.path.join(OUT, filename))
        print(f"{filename}: {family} {coords}")
    src = TTFont(source)["name"]
    for rid in (0, 13, 14):
        value = src.getDebugName(rid)
        if value:
            notices.append(value)
    return notices


def main() -> None:
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    os.makedirs(OUT, exist_ok=True)
    notices = ["DM Sans:"] + build(sys.argv[1], DM_SANS) + ["", "Bricolage Grotesque:"] + build(sys.argv[2], BRICOLAGE)
    with open(os.path.join(OUT, "LICENCIA-FUENTES.txt"), "w", encoding="utf-8") as f:
        f.write("Fuentes incluidas en Renombrador Masivo (instancias estáticas, renombradas con el prefijo \"RM\").\n")
        f.write("Se distribuyen bajo la SIL Open Font License 1.1: https://openfontlicense.org\n\n")
        f.write("\n".join(notices) + "\n")
    print("Aviso de licencia escrito.")


if __name__ == "__main__":
    main()
