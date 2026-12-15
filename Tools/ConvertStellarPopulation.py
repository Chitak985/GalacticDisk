"""Convert explicitly prepared stellar bins/spectra into V3 Population children.

Standard library only. This does not infer an IMF, ages, metallicities, survey
completeness or bolometric corrections. See docs/PhysicalLightingV3.md.
"""
import argparse
import csv
import math
from pathlib import Path


def number(value, lo, hi, name):
    result = float(value)
    if not math.isfinite(result) or not lo <= result <= hi:
        raise ValueError(f"{name} must be finite and between {lo} and {hi}")
    return result


def scalar_text(value, name):
    value = str(value).strip()
    if not value or any(c in value for c in '{}\r\n=') or '//' in value:
        raise ValueError(f"{name} must be nonempty config-safe text")
    return value


def fmt(value):
    return format(value, '.9g')


def spectrum(path):
    with path.open(newline='', encoding='utf-8-sig') as stream:
        reader = csv.DictReader(stream)
        if set(reader.fieldnames or ()) != {'wavelength_nm', 'relative_per_nm'}:
            raise ValueError('Spectrum CSV requires wavelength_nm,relative_per_nm')
        points = [(number(r['wavelength_nm'], .01, 1e8, 'wavelength_nm'),
                   number(r['relative_per_nm'], 0, 1e20, 'relative_per_nm'))
                  for r in reader]
    if not 2 <= len(points) <= 4096:
        raise ValueError('Spectrum needs 2..4096 points; resample finer inputs explicitly')
    points.sort()
    if any(a[0] >= b[0] for a, b in zip(points, points[1:])):
        raise ValueError('Spectrum wavelengths must be distinct')
    if sum((b[0]-a[0])*(a[1]+b[1])*.5 for a, b in zip(points, points[1:])) <= 0:
        raise ValueError('Spectrum has zero energy')
    return points


def convert(source, total_stars, provenance):
    source = Path(source)
    total_stars = number(total_stars, 1, 1e15, 'total stars')
    provenance = scalar_text(provenance, 'provenance')
    required = {'name', 'number_weight', 'luminosity_solar', 'radius_solar'}
    optional = {'temperature_kelvin', 'spectrum_csv', 'represented_bolometric_fraction'}
    with source.open(newline='', encoding='utf-8-sig') as stream:
        reader = csv.DictReader(stream)
        columns = set(reader.fieldnames or ())
        if not required <= columns or columns - required - optional:
            raise ValueError(f'Population CSV requires {sorted(required)}; optional: {sorted(optional)}')
        rows = list(reader)
    if not 1 <= len(rows) <= 24:
        raise ValueError('Use 1..24 explicit representative bins per population')
    types, names = [], set()
    for row in rows:
        name = scalar_text(row['name'], 'type name')
        if name in names:
            raise ValueError('Type names must be unique')
        names.add(name)
        weight = number(row['number_weight'], 1e-7, 1e8, 'number_weight')
        power = number(row['luminosity_solar'], 1e-6, 1e8, 'luminosity_solar')
        radius = number(row['radius_solar'], .001, 10000, 'radius_solar')
        temperature = number(row.get('temperature_kelvin') or 0, 0, 100000, 'temperature_kelvin')
        if 0 < temperature < 500:
            raise ValueError('temperature_kelvin must be zero or at least 500 K')
        template = (row.get('spectrum_csv') or '').strip()
        lines = ['StellarType', '{', f'    name = {name}', f'    provenance = {provenance}',
                 f'    numberWeight = {fmt(weight)}', f'    luminositySolar = {fmt(power)}',
                 f'    radiusSolar = {fmt(radius)}', f'    temperatureKelvin = {fmt(temperature)}']
        if template:
            fraction = number(row.get('represented_bolometric_fraction') or '', 1e-7, 1, 'represented_bolometric_fraction')
            points = spectrum(source.parent / template)
            lines += ['    Spectrum', '    {', '        kind = Tabulated',
                      f'        representedBolometricFraction = {fmt(fraction)}',
                      f'        provenance = {provenance}']
            for wavelength, flux in points:
                lines += ['        Point', '        {', f'            wavelengthNm = {fmt(wavelength)}',
                          f'            relativePerNm = {fmt(flux)}', '        }']
            lines += ['    }']
        elif temperature == 0:
            raise ValueError('Each bin needs a positive temperature or a spectrum_csv')
        elif row.get('represented_bolometric_fraction'):
            raise ValueError('represented_bolometric_fraction requires spectrum_csv')
        lines += ['}']
        types.append((name, weight, power, lines))
    total = total_stars * math.fsum(t[1]*t[2] for t in types) / math.fsum(t[1] for t in types)
    if total > 1e16:
        raise ValueError('Calibrated luminosity exceeds 1e16 solar luminosities')
    lines = ['// Paste inside one V3 Population. Requires Observation/spectralRendering = true.',
             '// Counts and number weights are author supplied, not inferred by this converter.',
             'StellarCalibration', '{', f'    totalStarCount = {fmt(total_stars)}',
             f'    provenance = {provenance}', '}', 'Spectrum', '{', '    kind = StellarMixture',
             f'    provenance = {provenance}', '}']
    for _, _, _, entry in sorted(types):
        lines += entry
    return '\n'.join(lines) + '\n'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--total-stars', type=float, required=True)
    parser.add_argument('--provenance', required=True)
    args = parser.parse_args()
    try:
        result = convert(args.source, args.total_stars, args.provenance)
        with args.output.open('x', encoding='utf-8', newline='\n') as stream:
            stream.write(result)
    except (OSError, ValueError, KeyError, TypeError) as error:
        parser.error(str(error))
    print(f'Wrote {args.output}; no source files changed.')


if __name__ == '__main__':
    main()
