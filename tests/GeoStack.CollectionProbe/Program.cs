// Copyright 2026 shinKatana0
// SPDX-License-Identifier: Apache-2.0
using GeoStack.Core;

// Owned synthetic subprocess only. Never loaded by the application or injected into a process.
if(args.Length!=3||!Path.GetFullPath(args[0]).Contains("\\.local\\",StringComparison.OrdinalIgnoreCase))return 2;
var store=new ImportedCollectionStore(args[0]);
var boundary=Enum.Parse<CollectionImportBoundary>(args[2]);
store.Boundary=point=>{if(point==boundary)Environment.Exit(73);};
await store.ImportAsync(args[1]);
return 0;
