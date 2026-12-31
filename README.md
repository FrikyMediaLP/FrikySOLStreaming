# FrikySOLStreaming

FrikySOLStreaming is a satellite imagery plugin for [Sol](https://github.com/RSS-Reborn/Sol-Configs/wiki), the Kerbal Space Program planet pack by [BallisticFox](https://github.com/ballisticfox). As you fly over Earth, it streams [EOX Sentinel-2 Cloudless 2024](https://tiles.maps.eox.at/) imagery onto Sol's terrain.

**FrikySOLStreaming currently supports Windows only.** Its dependencies include WinINet, the Windows networking API used to work around Unity's TLS connection issues with EOX.

## In flight

| Streaming off | Streaming on |
| :---: | :---: |
| ![Rocket climbing over Sol's launch site](screenshots/launch-off.png) | ![Roads, buildings and wetlands visible beneath the rocket](screenshots/launch-on.png) |
| ![Sol's coastline seen from above the clouds](screenshots/coast-off.png) | ![Satellite imagery showing coastal towns, lakes and beaches](screenshots/coast-on.png) |

## Estimated requirements

With the default settings, without KSP and Sol added in - these are optimistic estimates and actual usage can be higher.

| Resource | Extra space | What uses it |
| --- | --- | --- |
| RAM | ~64 MiB | Download buffers, image decoding and terrain meshes |
| Disk space | ~100 MiB to start | The plugin is under 1 MiB. The tile cache grows as you explore and has no automatic size limit. |
| VRAM | ~128 MiB | Tile textures and zoom layers. Higher altitudes and larger tile radii increase usage. |

## Install

1. Start with a working KSP installation running Sol at real scale. You can use any  terrain texture resolution you like, since they will be replaced by this mod / only serve as a fallback.
2. Merge the `GameData` folder with your `Kerbal Space Program/GameData/` folder.
3. Launch KSP and click the globe button on the flight toolbar to open the settings.

## Build

Use the .NET SDK with support for .NET Framework 4.8.

1. Copy `Environment.example.props` to `Environment.props` and set `KSPRoot` to your KSP installation folder.
2. Run `dotnet build -c Release` from this folder.
3. Copy `bin/Release/GameData/FrikySOLStreaming` into KSP's `GameData` folder.

## How streaming works

The plugin uses your vessel's latitude and longitude to select a grid of tiles at quality level 14. It adds progressively coarser layers out to the horizon.

The plugin download satelite data as you move and caches them localy. It keeps overlapping tile quality levelss and displays the sharpest available version for each area while finer tiles load.

<details>
<summary>See the quality layers in Debug mode</summary>

The green tiles show the finest detail at zoom 14. The pink, blue and yellow tiles cover progressively wider areas at lower zoom levels.

![Debug view of the coastline with colored tiles showing the different zoom levels](screenshots/zoom-levels.png)

</details>

## Settings

| Setting | Default | Effect |
| --- | --- | --- |
| Streaming | On | Turns the imagery overlay and new tile requests on or off. |
| Debug | Off | Logs tile activity and tints each quality level a different color. |
| Ground radius | 2 tiles | Sets the starting radius and the minimum for every layer. A radius of 2 gives a 4 × 4 grid. |
| Maximum radius | 10 tiles | Caps the highest-detail grid as you climb. Larger grids use more GPU memory. |
| Altitude scale | 6 km | Sets the altitude of the first radius increase. Higher values slow growth. |
| Radius drop | 1 tile | Reduces the radius at each coarser quality level until it reaches the ground radius. Zero keeps it constant. |
| Minimum distance | 10 km | Extends coverage to at least this distance when the horizon is closer. |

With the defaults, the finest grid grows to 6 × 6 tiles at 6 km altitude and 8 × 8 at 24 km. At 24 km, the next two layers use 6 × 6 and 4 × 4 tiles, each covering a wider area.
