"""Reproduce the bundled synthetic field. No survey/observational data is used.

Full box: 1.2 x 0.6 x 1.2 kpc. Center: (8.276, 0.0208, 0) in the example
DiffuseISM's component frame. Scalars multiply that component's extinction.
Cavity/shell/filament/cloud dimensions and opacity are illustrative choices.
"""
import argparse
import array
import math
import pathlib
import struct
import sys


def generate(destination):
    nx, ny, nz = 128, 64, 128
    values = array.array("f")
    for z in range(nz):
        pz = ((z + 0.5) / nz - 0.5) * 1.2
        for y in range(ny):
            py = ((y + 0.5) / ny - 0.5) * 0.6
            for x in range(nx):
                px = ((x + 0.5) / nx - 0.5) * 1.2
                base = math.exp(-abs(py + 0.0208) / 0.11) * math.exp(-px / 4.2)
                radius = math.sqrt((px / 0.15)**2 + (py / 0.095)**2 + (pz / 0.13)**2)
                cavity = 0.06 + 0.94 / (1 + math.exp(max(-60, min(60, -(radius - 1) * 14))))
                shell = 1 + 2 * math.exp(-((radius - 1.18) / 0.14)**2)
                filament = 2.5 * math.exp(-((px - 0.26 - 0.13 * math.sin(6 * pz)) / 0.035)**2 - ((py + 0.04) / 0.04)**2)
                cloud = 4 * math.exp(-((px + 0.31) / 0.055)**2 - ((py + 0.025) / 0.035)**2 - ((pz - 0.20) / 0.075)**2)
                values.append(base * cavity * shell + filament + cloud)
    if sys.byteorder != "little":
        values.byteswap()
    with pathlib.Path(destination).open("xb") as stream:
        stream.write(struct.pack("<4siii", b"GDD1", nx, ny, nz))
        values.tofile(stream)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=pathlib.Path)
    args = parser.parse_args()
    generate(args.destination)
