# Smart offline map downloads

## Consolidated regional coverage workflow

The consolidated 0.5 candidate uses the accepted compact Hybrid Atlas. Experimental worldwide vector packages are disabled in ordinary startup and absent from normal Map Manager navigation; old experimental references are preserved but ignored. Existing production 0.4 remains unchanged.

The offline preview proposes two separately selectable levels around actual library coordinates:

- **Local detail:** existing approximately 2 km margin, native zoom 10-15.
- **Regional context:** approximately 320 km-wide area around the complete media group, native zoom 8-10. It is simplified regional cartography, not worldwide intermediate street coverage. The wider footprint is necessary because the accepted renderer requires a complete visible raster surface. Camera limits use actual available native data; this does not promise local street detail throughout that footprint.

Both use the same native Protomaps range acquisition, geometry decoder, four localized Light/Dark raster styles, validation and atomic registration. No runtime development tools or new map engine are required. Existing readable context tiles are checked across the proposed footprint and levels; valid local detail is checked independently at actual photo coordinates. A library with installed local detail may therefore propose only missing context. Planning makes no HTTP requests.

Regional anchors use the complete geographic group, so a change in which local-detail files are missing does not move its context proposal. Identical context identities are deduplicated. This is bounded grouping, not an optimal countrywide tiling algorithm; neighboring independent groups can still have overlapping context footprints. No countrywide high-resolution download occurs automatically.

The preview distinguishes context/detail, shows bounds, media counts, installed status, unknown source download size, conservative installed-space bounds, provider/license and destination. Rows wrap and expose their complete text in tooltips. Confirm only the desired rows. Each region has the existing 128 MiB source-transfer limit and 512-tile limit. Unsupported large/polar groups remain explicitly unavailable. One worker prepares one region at a time; partial files never become catalog entries. Batch failures retain localized per-region error categories, while verified completed regions remain installed.

Actual archive/package sizes and coverage are recorded in each installed `manifest.json`; conservative preview bounds are not measured provider download sizes. Normal browsing remains offline and does not acquire maps. See [offline maps](OFFLINE_MAPS.md) for installation and storage guidance.

## Historical downloader implementation and measurements

GeoStack 0.5 provides an explicit, native Windows acquisition path for bounded geographic areas. It is available in the **separate candidate**, not promoted production. Normal map/media browsing stays offline.

## Use

1. Import photos/videos through Open Folder or additive file/folder drop.
2. Open **Maps → Download Detailed Maps for My Library**.
3. Review geographic areas, media counts, bounds, installed/missing status, zoom 10–15, provider, attribution, unknown sizes and conservative installed-space bounds. Without reliable city boundaries, the label says “Area near” a verified region/country plus coordinates; it does not invent a city assignment.
4. Deselect unnecessary areas. Isolated singleton locations in a larger library start deselected for review. Files without GPS never create downloads.
5. Choose **Download All Missing Maps**. This is the network confirmation. A separate warning appears when the conservative installed bound exceeds 1 GiB.
6. Watch region/tile/byte progress. Cancel preserves verified completed regions and removes this operation's unfinished files. Reopen the plan to continue missing regions.
7. Installed maps appear in Map Manager. Activate or Show Map Coverage; use ordinary media navigation. Restart and browse without network access.

The preview performs no HTTP requests. A download requests only byte ranges from a fixed public Protomaps archive. No photographs, videos, filenames, EXIF records, database or coordinate list is uploaded. Requested archive ranges can reveal the geographic areas being prepared. There is no telemetry, account, subscription or background downloading.

## Verified compatibility path

`Protomaps PMTiles v3 (vector MVT) → bounded range extraction → native C# protobuf/geometry decode → WPF raster preparation → four PNG raster MBTiles → existing Map Manager / Hybrid Atlas`.

This is not direct PMTiles import, MapLibre style support, raw PBF rendering or a universal format converter. No Python, QGIS, Java, Planetiler, browser engine or additional runtime helper is required. Existing local MBTiles import continues to reject unsupported vector-only archives.

One acquisition STA owns its WPF graphics and database writers. Four packages provide Light/English, Light/Russian, Dark/English and Dark/Russian. Labels use supplied translations where present and verified source names otherwise. The compact world/regional atlas and accepted composition/retained-pan implementation remain intact. Detailed raster is optional and the existing geographic fallback remains available.

## Planning

Planning uses original indexed GPS coordinates independently of visible thumbnail clustering. Nearby points are grouped on wrapped Web Mercator coordinates; a two-kilometre margin is added. Areas exceeding 512 source tiles across zooms 10–15 are subdivided. Near-antimeridian areas wrap correctly. Latitude at or beyond 80 degrees is explicitly unsupported by this acquisition scope.

Coverage is checked against actual readable local packages and actual zoom-15 tile presence, with image decoding in the UI's background analysis. A package name is not coverage proof. Context-only maps do not qualify as detailed coverage. Valid disabled detail packages still count as installed: enable them in Map Manager instead of downloading duplicates. Malformed, disconnected and unavailable references are reported; network-share references are not probed by this planner. The geographic administrative resolver and `.gsgeo` packages remain separate from visual downloads.

An isolated-location heuristic prevents one distant singleton from enlarging another area's download. It is a review aid, not proof that a coordinate is erroneous. No location is silently discarded. Coordinate grouping can produce several areas near one large city; this is a bounded-area downloader, not an authoritative worldwide city catalog.

## Storage and recovery

Maps default to `data/Maps/Library/` (or `Maps/Library/` under `--data`). Temporary directories have operation-specific `.pending-<GUID>` names. Tile databases are written transactionally, sample-decoded and inspected; SHA-256 checksums, source identity, freshness, bounds, tile/feature counts and attribution are written to `manifest.json`. Only a completed verified directory is renamed into place and then atomically cataloged. Working existing packages are never overwritten.

Cancellation removes owned staging files, with bounded worker-side retries for transient Windows file locks. Persistent access denial can leave an unregistered pending directory. An application/power interruption can leave an unregistered `.pending-*` directory; it is never a valid installed map. There is no byte-level resume in this version. Verified completed areas are reused by replanning, providing region-level continuation. If catalog writing fails after preparation, the verified archive remains available for manual import; it is not silently deleted. Removing a catalog reference never silently deletes external map files.

Limits: one region job and one request at a time, three attempts for transient HTTP failures/timeouts, 30-second request timeout, 128 MiB source-transfer cap per region, bounded range/decompression/directory/geometry budgets, and eight lazily opened coverage-query readers. Disk preflight uses a conservative uncompressed four-style bound plus safety space. Unknown actual PNG/source sizes stay explicitly unknown; estimates are not published provider sizes.

## Regional download example

Prague was not in the existing six-city catalog. Synthetic GPS at 50.087 N, 14.421 E produced a real source acquisition with 55 tiles, roads/buildings/water and four styles. Initial source transfer was 4,938,512 bytes; resulting MBTiles totaled 65,396,736 bytes (62.37 MiB). Source freshness: 2026-03-31. These figures describe this area, not other cities. See [map providers](MAP_DOWNLOAD_PROVIDERS.md) for source details.

Provider availability is not a universal coverage guarantee. Missing source tiles, unsupported metadata/compression, corrupt geometry, changed archive identity, insufficient disk or validation failures reject the affected area and preserve earlier completed regions. Large archives are not bundled with the core runtime. Check provider terms before redistributing downloaded data.
