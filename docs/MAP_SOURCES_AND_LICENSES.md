# Geographic data accompanying the Windows portable candidate

GeoStack-owned application code is Apache-2.0. Geographic databases retain the terms below.

Natural Earth: countries.geojson, cities.geojson, world.gsbase and world.gsatlas are public-domain data and simplified derivatives. Made with Natural Earth. Source revisions and hashes remain in the accompanying geography and atlas manifests. Historical urban footprints are approximate settlement extents.

## Complete adapted databases (ODbL 1.0)

Copyright OpenStreetMap contributors. Data obtained through Protomaps, version 4.14.3 / OSM 2026-03-31. These are adapted databases, not merely rendered map images. Their complete machine-readable contents are included in this same ZIP, under ODbL 1.0, without additional charge or access restrictions:

| Path under GeoStack/ | Bytes | SHA-256 |
|---|---:|---|
| geography/urban-roads.gslite | 10103846 | 5C96CA65FE8816DA0D13F604D383DCFDD63FD5088E90125A4E430E03783CDBBB |
| atlas/zurich.gsatlas | 1992989 | F68A08301A3D6883960FAFF74D89F50D24513ABAD3E24A5214E66E43B4EFA1F5 |
| atlas/warsaw.gsatlas | 1648390 | 3BDFCA843C5F27A57D64486BED85877EAC3A3FFA7B9CDA53E4F88BB06578C399 |

This is the complete adapted-database access arrangement under ODbL section 4.6(a). A planet download is not required. Full license: licenses/ODbL-1.0.txt. Attribution and upstream terms: https://www.openstreetmap.org/copyright and https://opendatacommons.org/licenses/odbl/1-0/ . Source: https://data.source.coop/protomaps/openstreetmap/v4.pmtiles . Natural Earth: https://www.naturalearthdata.com/about/terms-of-use/ .

Changes include geographic selection, class filtering, grouping, coordinate quantization and simplification. Urban Lite+ retains generalized motorway/trunk/primary geometry. Original source-layer identities and hashes remain in the manifests. Independent public-domain contents retain their rights; Apache-2.0 is not imposed on these databases.

The accompanying compliance/read-adapted-geography.py uses only the Python standard library to inspect or export the entire data. Python is not needed by the application. For example, from the extracted GeoStack directory:

```powershell
python compliance/read-adapted-geography.py --file geography/urban-roads.gslite
python compliance/read-adapted-geography.py --file atlas/zurich.gsatlas
python compliance/read-adapted-geography.py --file atlas/warsaw.gsatlas
```

Format: .gsatlas is gzip-compressed UTF-8 JSON retaining features, labels and coordinates. .gslite is the versioned binary road format decoded by the accompanying reader, retaining all stored pieces and vertices. Optional GeoJSON export refuses to overwrite an existing output file.

## Optional maps and administrative boundaries

No user-installed maps, catalog, Overture administrative-boundary package, geoBoundaries test fixture or personal map profile is bundled. Geographic city containment supports separately installed compatible packages. Optional packages retain their own per-record sources, attribution, database access and licenses; this core-package notice does not clear their redistribution. Overture divisions can include ODbL and CC BY contents; recorded Esri, Maps Entity Variant Names, geoBoundaries and Wikidata attribution must travel with applicable packages. Optional raster Produced Works and adapted vector databases have different obligations. No worldwide atlas was regenerated.
