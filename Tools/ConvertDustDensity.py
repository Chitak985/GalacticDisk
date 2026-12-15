"""Convert explicit scalar densities to GalacticDisk's GDD1 format (stdlib only).

Input: numeric CSV/whitespace values, x fastest, then y, then z. # comments
are allowed. Values are dimensionless multiples of a Dust's extinctionPerKpc;
-1 marks unknown coverage; 0 is known vacuum. No unit/frame conversion occurs.
Record dimensions, transform, coverage and provenance in the DensityField node.
"""
import argparse
import array
import math
import pathlib
import re
import struct
import sys


def convert(source, destination, shape):
    count = math.prod(shape)
    if any(n < 2 or n > 512 for n in shape) or count > 16777216:
        raise ValueError("Shape must be 2..512 per axis, at most 16,777,216 cells")
    values = array.array("f")
    with pathlib.Path(source).open(encoding="utf-8-sig") as stream:
        for line_number, line in enumerate(stream, 1):
            for token in re.split(r"[,\s]+", line.split("#", 1)[0].strip()):
                if not token:
                    continue
                value = float(token)
                if not math.isfinite(value) or (value != -1 and not 0 <= value <= 100000):
                    raise ValueError(f"Invalid density at line {line_number}: {token}")
                values.append(value)
                if len(values) > count:
                    raise ValueError("Input contains more values than the requested shape")
    if len(values) != count:
        raise ValueError(f"Expected {count} values; found {len(values)}")
    destination = pathlib.Path(destination)
    if destination.resolve() == pathlib.Path(source).resolve():
        raise ValueError("Input and output must be different files")
    if destination.exists():
        raise ValueError("Output already exists; choose a new path")
    if sys.byteorder != "little":
        values.byteswap()
    with destination.open("xb") as stream:
        stream.write(struct.pack("<4siii", b"GDD1", *shape))
        values.tofile(stream)
    return len(values)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=pathlib.Path)
    parser.add_argument("destination", type=pathlib.Path)
    parser.add_argument("--shape", type=int, nargs=3, required=True, metavar=("NX", "NY", "NZ"))
    args = parser.parse_args()
    try:
        count = convert(args.source, args.destination, args.shape)
    except (OSError, ValueError, OverflowError) as error:
        parser.error(str(error))
    print(f"Wrote {count} center-sampled densities to {args.destination}")


if __name__ == "__main__":
    main()
