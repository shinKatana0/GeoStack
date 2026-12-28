# Unchanged third-party source access

The 0.5.6 package retains the exact media tool files distributed in the official GeoStack 0.5.5 release. The build checks every retained tool file against the verified released portable template. Component-specific licenses and notices remain in licenses/ and compliance/.

Matching complete FFmpeg sources, zlib, toolchain inputs and rebuild scripts:
https://github.com/shinKatana0/GeoStack/releases/download/v0.5.5/GeoStack-0.5.5-ffmpeg-sources-RC4.zip
SHA-256: 7D0D0CEE582C0A7929BEE9CE30F5D2E45EA02B641A16DFB76200CC9452BB0615

Matching Perl native sources, rebuild inputs and notices:
https://github.com/shinKatana0/GeoStack/releases/download/v0.5.5/GeoStack-0.5.5-perl-notices-and-sources-RC4.zip
SHA-256: B3547AE94A1B6D52050950A40BCA9C855AE9313D25624930F2EC592414DF5C4F

Geographic adapted databases and readable export tools accompany the portable package itself; see GEOGRAPHIC_DATA.md and GEOGRAPHIC_DATA.ru.md. No additional source or map download happens during offline browsing.

## Windows build identity

The Windows executable records build revision 145d0fb1e77a36f8de8b989a305f0c95e82b3191.
Use the v0.5.6 tag or its accompanying source ZIP for the corresponding Windows
source. The public snapshot contains the same Windows implementation, resources
and project files. It excludes mobile development files and updates documentation
and the publication checklist. A local build from the tag records its own Git ID.
