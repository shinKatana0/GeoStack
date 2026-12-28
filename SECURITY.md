English | [Russian](SECURITY.ru.md)

# Security and privacy

<!-- section:reporting -->
## Reporting a vulnerability

Do not post credentials, personal media, GPS/EXIF data, indexes or operation journals in public issues. If private vulnerability reporting is available under this repository's Security tab, use it. Otherwise, open a brief issue asking for a private contact without disclosing the vulnerability or sensitive details.

<!-- section:privacy -->
## Files and map downloads

Browsing works offline without telemetry. Map downloads require confirmation and reveal the requested geographic areas to the provider. Copy preserves originals. Move removes sources only after a verified transfer; keep backups and review interrupted operations. Removing an item from the Media Library never deletes its file. Obtain map packages and media tools from trusted sources.

<!-- section:limits -->
## Sharing data safely

Review files, screenshots and logs before sharing them: automated privacy checks cannot find every sensitive detail. If a credential is exposed, revoke or rotate it with its provider; do not repeat its value in a public report.

Keep Windows protections enabled. Unsigned builds may be blocked by Smart App Control or other security policy; an open-source license does not replace code signing.

Before publishing, use a clean checkout with Pillow and Gitleaks installed.
Run `python scripts/review_publication.py BASE VERSION LICENSES.json` with the
last public commit, proposed version and independently checked license hashes.
Keep identity terms in a private file outside the checkout (`--identity-file`).
Review each finding by line against localized resources, fixtures and upstream
attribution. Compare translations, commands, anchors and screenshots manually.
Scan the full proposed history and extracted packages with Gitleaks using
`--redact=100`. Check taggers, CI logs, native licenses and corresponding
sources. Run `python scripts/verify_release.py ASSETS MANIFEST` on the exact
upload set and again on fresh downloads. Keep reports private.
