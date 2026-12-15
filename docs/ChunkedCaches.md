# Generated cache chunks

Generated caches larger than **90,000,000 bytes (90 decimal MB)** are now stored as a small index and adjacent numbered parts. This stays below GitHub's file limit using either common definition of MB. The physical-field, stellar, particle and legacy cache formats all use this storage layer. Smaller caches retain their original single-file representation, and existing unsplit caches remain readable.

The original filename, such as `abc.gdstars`, becomes a 56-byte `GDCHNK01` index. Its parts have names like `abc.gdstars.<generation>.part0000`, `.part0001`, and so on. Keep the index and **all** its parts together in the same directory. Config paths do not change. No manual concatenation or full-size reconstruction on disk is needed to load them.

The loader presents the parts as one seekable stream, retaining the original cache header, key, compressed payload and SHA256 verification. Data is not resampled or reduced. Missing, truncated or modified data follows the existing warning/regeneration behavior. Synchronous, raw background and typed background readers use the same implementation. The new representation is readable by this updated DLL; old DLLs cannot load chunked caches.

Large writes are split before publication, including on background cache writers. A new generation is published by replacing only the index after its parts are complete. Existing readers retain their open old-generation handles. Failed/canceled preparation removes private files, and normal replacement/eviction removes entire groups. Quotas count the index plus all part bytes. Abandoned part generations older than one day are cleaned during cache pruning; active generations are retained.

## Existing caches

The two oversized files found in this checkout were generated V3 caches, rather than imported stellar population data:

| Logical file | Original size | Parts after migration |
| --- | ---: | --- |
| Stellar catalog | 113,866,901 bytes | 90,000,000 + 23,866,901 bytes |
| Physical fields | 185,048,728 bytes | 90,000,000 + 90,000,000 + 5,048,728 bytes |

Both were converted without changing their logical bytes; backups are outside the repository. New large cache writes split automatically. A DLL update can still invalidate installation-specific cache keys and require a fresh bake, which also writes chunks automatically.

Generated files under `GalacticDisk/PluginData/` are now ignored by Git. They depend on the model, build and installation, are rebuilt as needed, and should not be committed or included in release packages. Ignoring files does not remove files already committed in older Git history; this change does not rewrite history or create commits.

## Conversion and verification tool

The optional standard-library Python tool can convert an existing generated cache while preserving its original logical bytes:

```powershell
python Tools/SplitGeneratedCache.py "path/to/file.gdstars"
python Tools/SplitGeneratedCache.py --verify "path/to/file.gdstars"
```

Use it with KSP closed. It validates the original GDBC checksum, writes and verifies parts, then replaces the original filename with the index. A failed conversion before publication leaves the original intact. It supports only generated GalacticDisk cache extensions, not arbitrary source assets. Splitting the repository's imported density fields or textual stellar-population inputs is unnecessary for the files currently present.

## Checks

```powershell
python -m unittest discover -s Tests -p TestChunkedCache.py
./Tests/Run-ChunkedCacheChecks.ps1
```

Checks exercise cross-part reads/seeks, legacy files, replacement while an old reader is open, canceled publication, missing/truncated parts, unsafe indexes, altered payload checksums, automatic large-file splitting, background and synchronous decoding, logical quota accounting, group eviction and orphan cleanup. The actual migrated large caches were also checksum-verified and fully decompressed through the updated C# loader. Tests do not change galaxy rendering or README files.
