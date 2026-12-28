[English](WINDOWS_056.md) | [Russian](WINDOWS_056.ru.md)

# Windows 0.5.6

<!-- section:maps-memory -->
## Maps and memory

Open **Maps → Download Maps for My Photos**. GeoStack uses indexed GPS locations, combines overlapping areas within its existing coverage limits and marks installed detail. Photos without GPS do not generate proposals. Select areas and confirm before downloading. Download sizes are unavailable in advance; displayed storage limits are conversion budgets. Regional context is optional and separate from local detail. Geographic Data manages administrative boundaries separately.

Cancel stops the current operation; verified completed maps remain usable. Retry the remaining selection. Use Show Map Coverage to return to the selected area. Existing maps and original media remain unchanged.

Previews now have a 32 MiB decoded-image cache budget. Urban Lite roads retain their original coordinates and styling, with up to 512 lazily created drawing geometries. Regional atlas loading avoids temporary arrays for individual coordinates. Closing a preview releases its displayed image. Opening dialogs no longer replaces unchanged theme resources throughout the application.
