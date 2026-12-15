"""Split generated GalacticDisk caches without changing their logical bytes.

Uses only the Python standard library. The matching mod reads the small index at
the original filename; adjacent generation-named parts must travel with it.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import struct
import uuid

MAGIC = b'GDCHNK01'
INDEX = struct.Struct('<8sqii32s')
CHUNK_BYTES = 90_000_000
EXTENSIONS = {'.gdphysical', '.gdstars', '.gdlegacycloud', '.gdlegacystars', '.gdv2structure', '.gdparticles'}


def digest(paths):
    h = hashlib.sha256()
    for path in paths:
        with path.open('rb') as stream:
            while block := stream.read(1024 * 1024):
                h.update(block)
    return h.hexdigest()


def parts(path):
    with path.open('rb') as stream:
        header = stream.read(INDEX.size)
    if header[:8] != MAGIC:
        return [path]
    if len(header) != INDEX.size or path.stat().st_size != INDEX.size:
        raise ValueError('Invalid chunk index length')
    _, length, size, count, token = INDEX.unpack(header)
    token = token.decode('ascii')
    if not (0 < length <= 2**31 and 0 < size <= CHUNK_BYTES and 0 < count <= 4096
            and count == (length + size - 1) // size
            and len(token) == 32 and all(c in '0123456789abcdef' for c in token)):
        raise ValueError('Invalid chunk index')
    result = [path.with_name(f'{path.name}.{token[:16]}.part{i:04d}') for i in range(count)]
    for i, part in enumerate(result):
        if part.stat().st_size != min(size, length - i * size):
            raise ValueError(f'Truncated chunk: {part}')
    return result


def verify(path):
    files = parts(path)
    header = bytearray()
    h = hashlib.sha256()
    length = 0
    for part in files:
        with part.open('rb') as stream:
            while block := stream.read(1024 * 1024):
                length += len(block)
                if len(header) < 84:
                    take = min(84 - len(header), len(block))
                    header.extend(block[:take])
                    block = block[take:]
                h.update(block)
    if (len(header) != 84 or header[:4] != b'GDBC'
            or struct.unpack_from('<i', header, 4)[0] != 1
            or struct.unpack_from('<q', header, 76)[0] != length - 84
            or h.digest() != header[44:76]):
        raise ValueError(f'Cache header or checksum mismatch: {path}')
    return dict(path=str(path), logicalBytes=length, parts=len(files), sha256=digest(files))


def split(path, chunk_bytes=CHUNK_BYTES):
    path = Path(path)
    if path.suffix not in EXTENSIONS:
        raise ValueError('Choose a generated GalacticDisk cache file')
    if not 1 <= chunk_bytes <= CHUNK_BYTES:
        raise ValueError('chunk_bytes must be 1..90,000,000')
    original = verify(path)
    if parts(path) != [path] or original['logicalBytes'] <= chunk_bytes:
        return original
    token = uuid.uuid4().hex
    temporary = path.with_name(f'{path.name}.{token}.tmp')
    created = []
    published = False
    try:
        with path.open('rb') as source:
            remaining = original['logicalBytes']
            while remaining:
                part = path.with_name(f'{path.name}.{token[:16]}.part{len(created):04d}')
                with part.open('xb') as target:
                    created.append(part)
                    take = min(chunk_bytes, remaining)
                    while take:
                        block = source.read(min(take, 1024 * 1024))
                        if not block:
                            raise ValueError('Source truncated during split')
                        target.write(block)
                        take -= len(block)
                        remaining -= len(block)
                    target.flush()
                    os.fsync(target.fileno())
        if digest(created) != original['sha256']:
            raise ValueError('Chunk reconstruction differs from source')
        with temporary.open('xb') as index:
            index.write(INDEX.pack(MAGIC, original['logicalBytes'], chunk_bytes, len(created), token.encode('ascii')))
            index.flush()
            os.fsync(index.fileno())
        os.replace(temporary, path)
        published = True
        return verify(path)
    finally:
        temporary.unlink(missing_ok=True)
        if not published:
            for part in created:
                part.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('files', nargs='+', type=Path)
    parser.add_argument('--verify', action='store_true', help='Check existing files without splitting')
    args = parser.parse_args()
    for path in args.files:
        print(json.dumps(verify(path) if args.verify else split(path)))


if __name__ == '__main__':
    main()
