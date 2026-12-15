import importlib.util
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

TOOL = Path(__file__).resolve().parents[1] / 'Tools/ConvertStellarPopulation.py'
spec = importlib.util.spec_from_file_location('stellar_converter', TOOL)
tool = importlib.util.module_from_spec(spec)
spec.loader.exec_module(tool)


class StellarConverter(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.csv = self.root / 'bins.csv'

    def write(self, text):
        self.csv.write_text(text)

    def test_bolometric_bins_and_safe_output(self):
        self.write('name,number_weight,luminosity_solar,radius_solar,temperature_kelvin\n'
                   'hot,.1,100,5,20000\ncool,.9,.1,.3,3300\n')
        text = tool.convert(self.csv, 1e8, 'Synthetic check only')
        self.assertIn('totalStarCount = 100000000', text)
        self.assertLess(text.index('name = cool'), text.index('name = hot'))
        self.assertIn('kind = StellarMixture', text)
        out = self.root / 'output.txt'
        command = [sys.executable, str(TOOL), str(self.csv), str(out), '--total-stars', '1e8', '--provenance', 'Synthetic check only']
        self.assertEqual(subprocess.run(command, capture_output=True).returncode, 0)
        self.assertEqual(out.read_text(), text)
        self.assertNotEqual(subprocess.run(command, capture_output=True).returncode, 0)
        self.assertEqual(out.read_text(), text)

    def test_template_coverage_and_sorted_wavelengths(self):
        (self.root / 'spectrum.csv').write_text('wavelength_nm,relative_per_nm\n700,0\n400,0\n500,1\n')
        self.write('name,number_weight,luminosity_solar,radius_solar,spectrum_csv,represented_bolometric_fraction\n'
                   'template,1,1,1,spectrum.csv,.3\n')
        text = tool.convert(self.csv, 100, 'Synthetic template')
        self.assertIn('representedBolometricFraction = 0.3', text)
        self.assertLess(text.index('wavelengthNm = 400'), text.index('wavelengthNm = 500'))
        self.assertLess(text.index('wavelengthNm = 500'), text.index('wavelengthNm = 700'))
        self.write(self.csv.read_text().replace(',.3', ','))
        with self.assertRaises(ValueError):
            tool.convert(self.csv, 100, 'Synthetic template')

    def test_reject_invalid_and_ambiguous_inputs(self):
        header = 'name,number_weight,luminosity_solar,radius_solar,temperature_kelvin\n'
        for row in ['bad,nan,1,1,5772', 'bad,-1,1,1,5772', 'bad,1,1,1,0', 'bad,1,1,1,300', 'bad{,1,1,1,5772']:
            self.write(header + row + '\n')
            with self.assertRaises(ValueError):
                tool.convert(self.csv, 100, 'Synthetic')
        self.write(header+'same,1,1,1,5772\nsame,1,1,1,5772\n')
        with self.assertRaises(ValueError):
            tool.convert(self.csv, 100, 'Synthetic')
        self.write(header+'valid,1,1,1,5772\n')
        with self.assertRaises(ValueError):
            tool.convert(self.csv, 100, 'unsafe\n}')


if __name__ == '__main__':
    unittest.main()
