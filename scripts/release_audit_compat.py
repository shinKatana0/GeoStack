# Copyright 2026 shinKatana0
# SPDX-License-Identifier: Apache-2.0
"""Return the uppercase SHA-256 used by the geographic and runtime locks."""
import hashlib


def digest(path):
    value = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            value.update(block)
    return value.hexdigest().upper()
