[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD?style=flat-square)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/releases)
[![Build status](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/nuget.yml?branch=main&style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/actions/workflows/nuget.yml?branch=main)
[![Downloads](https://img.shields.io/github/downloads/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/total?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/releases)
[![SkyCD v3.0+](https://img.shields.io/badge/SkyCD-v3.0%2B-blue?style=flat-square)](https://github.com/SkyCD/SkyCD/releases)

# SkyCD Compressed Text Format

Opens and saves SkyCD catalogs in the compressed text format (`.cscd`): the same plain-text
catalog SkyCD already understands, squeezed so it takes up far less space on disk or in a backup.
After you install it, `.cscd` shows up as a choice whenever you open or save a catalog, and
catalogs you already saved in that format load back with all their entries intact. The format
borrows its text encoding from the **Legacy SkyCD Formats** plugin, so both plugins must be
installed and enabled.

## Installation

### From the SkyCD marketplace (recommended)

1. Open SkyCD and go to **Options → Plugins**.
2. Search for "SkyCD Compressed Text Format" in the marketplace and choose **Install**.
3. SkyCD activates the plugin; restart is not required.

The plugin needs **Legacy SkyCD Formats** 3.0.5 or later. If that plugin is not installed yet,
SkyCD tells you when you enable this one. Install it from the same list first if you prefer to
do it in order.

### Manual installation

1. Download the latest `SkyCD.Plugin.FileFormat.CompressedTextSkyCD.<version>.nupkg` from the
   [releases page](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/releases).
2. A `.nupkg` file is a ZIP archive: extract it and copy the files from `lib/net10.0/` (the plugin
   assembly and its `.deps.json`) into a new folder under your SkyCD plugin folder (set under
   **Options → Plugins → Plugin folder**).
3. Install **Legacy SkyCD Formats** the same way. Without it the compressed format stays
   unusable.
4. In **Options → Plugins**, rescan the plugin folder if SkyCD does not pick the plugin up.

## Opening a catalog

Choose **File → Open...** (`Ctrl+O`), set the file type list to **SkyCD Compressed Text Format**
and pick a file such as `game-collection.cscd`. To write one, choose **File → Save as...** (`F12`)
and keep that file type. **File → Save** (`Ctrl+S`) then keeps writing the same `.cscd` file, so
the compressed format stays the catalog's format until you save it somewhere else.

## What this plugin supports

Opening a `.cscd` catalog:

- **Folders and entries**: the folder tree, entry names and sizes stored in the file load back. A
  top-level name such as `C:` or `[Disc]` becomes a media (disc) entry, and a line that holds an
  `https://` address becomes a network entry under its host.
- **Sizes**: stored as human-readable values such as `[1.5 KB]` rather than exact byte counts, so a
  size can come back rounded.

Saving a `.cscd` catalog:

- SkyCD writes the catalog as one entry per line. The file holds entry paths and sizes only.
- Before the file is written, SkyCD lists the catalog data the format would drop and the entry
  names and sizes it cannot keep, so you know what the saved file will not carry back.

Not supported:

- **Catalog data beyond paths and sizes**: entry properties, tags, statuses, locations and virtual
  collections are not written; the save warning lists them.
- **Exact byte sizes**: a size can be stored rounded to a human-readable value, and the save
  warning lists the affected entries.
- **Names the layout would misread**: an entry whose written line would start with a hash sign
  stops the write before the file is created, because the text layout would read the line as a
  comment.
- **Cut-off files**: a `.cscd` file that was cut off mid-write is reported as a read error instead
  of loading a half-empty catalog.

## License

[MIT](LICENSE), the license the packaged `.nupkg` declares.

This repository has no `third-party-licenses/` directory: the plugin declares no non-SkyCD
`PackageReference`, so no dependency attribution duty exists yet. That directory appears as soon
as a dependency that requires attribution is added.

The compressed text format borrows its catalog line layout from the archived legacy SkyCD
implementation, whose source carries a BSD-3-Clause redistribution notice (Copyright (c) 2004,
MekDrop). That notice ships with the package as [LEGACY-NOTICES.txt](LEGACY-NOTICES.txt), and the
original Visual Basic implementation stays in Git history and the historical releases.

## Contributing

- Report bugs and request features through [GitHub Issues](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/issues).
- To fix a bug or add a feature, fork the repository and open a pull request against `main`.
- Development setup: the current .NET SDK; check out [SkyCD](https://github.com/SkyCD/SkyCD) at `main`
  under `.host/SkyCD` (or point the MSBuild property `SkyCDHostRoot` at that checkout);
  restore requires access to the SkyCD GitHub Packages feed.
- Build and test: `dotnet build SkyCD.Plugin.FileFormat.CompressedTextSkyCD.slnx -c Release` and `dotnet test SkyCD.Plugin.FileFormat.CompressedTextSkyCD.slnx -c Release --no-build`.