"""Verify an independently reviewed SHA256SUMS.txt against a flat asset folder."""
import hashlib
import re
import sys
import zipfile
from pathlib import Path


def verify(folder: Path, manifest: Path) -> None:
    if folder.is_symlink() or manifest.is_symlink():
        raise ValueError("Unexpected link")
    expected = {}
    for line in manifest.read_text(encoding="utf-8").splitlines():
        match = re.fullmatch(r"([0-9a-fA-F]{64})  ([A-Za-z0-9][A-Za-z0-9._+-]*)", line)
        if not match or match[2].lower() in expected or match[2].endswith("."):
            raise ValueError("Invalid or duplicate manifest entry")
        expected[match[2].lower()] = (match[2], match[1].lower())
    if not expected or {p.name for p in folder.iterdir()} != {v[0] for v in expected.values()}:
        raise ValueError("Missing or unexpected assets")
    for name, digest in expected.values():
        path = folder / name
        if path.is_symlink() or not path.is_file() or not path.stat().st_size:
            raise ValueError("Invalid asset")
        with path.open("rb") as stream:
            if hashlib.file_digest(stream, "sha256").hexdigest() != digest:
                raise ValueError("Digest mismatch")
        names = [name]
        if path.suffix.lower() in {".zip", ".apk"}:
            with zipfile.ZipFile(path) as archive:
                seen = set()
                for entry in archive.infolist():
                    item = entry.filename.replace(chr(92), "/").rstrip("/")
                    if (not item or ":" in item or item.casefold() in seen
                            or any(part in {"", ".", ".."} for part in item.split("/"))
                            or (entry.external_attr >> 16) & 0o170000 == 0o120000):
                        raise ValueError("Unsafe archive entry")
                    seen.add(item.casefold())
                    # The .NET 10.0.14 release facade is also present in the
                    # verified 0.5.5 distribution. Reject any other bytes or path.
                    if item == "GeoStack/System.Diagnostics.Debug.dll":
                        if (entry.is_dir() or entry.file_size != 15656 or
                                hashlib.sha256(archive.read(entry)).hexdigest() !=
                                "ba04477089ee6fc9ae8c2a8e711905fe1d7a113c785cb168d28eccaed435400b"):
                            raise ValueError("Unexpected runtime facade")
                        continue
                    names.append(item)
        for item in names:
            if re.search(r"(?i)(^|[/_.-])(debug|testhost|startuphook|install[.]log|[^/]*[.](pfx|jks|keystore|dmp|log))($|[/_.-])", item.replace(chr(92), "/")):
                raise ValueError("Unexpected private or test content")


if __name__ == "__main__":
    verify(Path(sys.argv[1]), Path(sys.argv[2]))
