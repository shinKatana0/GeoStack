English | [Russian](WINDOWS_RELEASE.ru.md)

# Windows portable release

<!-- section:download -->
## Download status

GeoStack for Windows 11 x64 is available from the [latest official release](https://github.com/shinKatana0/GeoStack/releases/latest). Obtain the complete ZIP and SHA-256 checksums there. Do not use a locally compiled development folder as an official release.

<!-- section:install -->
## Install and start

Extract the complete ZIP into a new writable folder and run GeoStack.exe. No installer or system-wide .NET 10 installation is required. Keep tools, geography, atlas, licenses and compliance together. The executable is unsigned: Windows may warn or prevent it from running. No trusted Authenticode signature is claimed; do not disable Windows security protections.

Use disposable files for initial Copy to Location and Move to Location checks. Copy preserves originals. Move removes sources only after verified destination commitment and confirmation. Country/City proposals require appropriate administrative coverage; missing coverage is shown rather than guessed. Optional detailed-map downloads need authorization.

<!-- section:materials -->
## Sources and notices

Keep the application, checksums, GeoStack-0.5.6-ffmpeg-sources.zip and GeoStack-0.5.5-perl-notices-and-sources-RC4.zip available together. The application includes Apache-2.0 notices for GeoStack, separate third-party terms, geographic attribution, complete bundled ODbL adapted databases and a readable export tool. Optional downloaded maps retain their own terms. Standard Perl-object source access directions name the exact official Strawberry archive; source archives and original notices supply the other selected arrangements. See [third-party notices](../THIRD_PARTY_NOTICES.md) and [the selected runtime lock](../release/dependencies.lock.json).

<!-- section:source -->
## Source correspondence

GeoStack records build ID 145d0fb1e77a36f8de8b989a305f0c95e82b3191. The v0.5.6 tag provides the corresponding Windows source. The separate FFmpeg executable has been updated to 9.0.3. See [source access](../release/windows056/SOURCE_ACCESS.md).

Extended physical cross-volume transfer testing was not performed for this version. Build and verification scripts do not publish binaries.
