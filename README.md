[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD?style=flat-square)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/releases)
[![Build status](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/nuget.yml?branch=main&style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/actions/workflows/nuget.yml?branch=main)
[![Downloads](https://img.shields.io/github/downloads/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/total?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/releases)
[![SkyCD v3.0+](https://img.shields.io/badge/SkyCD-v3.0%2B-blue?style=flat-square)](https://github.com/SkyCD/SkyCD/releases)

# SkyCD Compressed Text Format

Opens and saves SkyCD catalogs in the compressed text format (`.cscd`) — the same plain-text
catalog SkyCD already understands, squeezed so it takes up far less space on disk or in a backup.
After you install it, `.cscd` shows up as a choice whenever you open or save a catalog, and
catalogs you already saved in that format load back with all their entries intact. The format
borrows its text encoding from the **Legacy SkyCD Formats** plugin, so both plugins must be
installed and enabled.

![SkyCD Options dialog with the plugin settings page open](.github/images/SkyCD.Plugin.FileFormat.CompressedTextSkyCD-options.png)

## Installation

### From the SkyCD marketplace (recommended)

1. Open SkyCD and go to **Options → Plugins**.
2. Search for "SkyCD Compressed Text Format" in the marketplace and choose **Install**.
3. SkyCD activates the plugin; restart is not required.

The plugin needs **Legacy SkyCD Formats** 3.0.5 or later. If that plugin is not installed yet,
SkyCD tells you when you enable this one — install it from the same list first if you prefer to
do it in order.

### Manual installation

1. Download the latest `SkyCD.Plugin.FileFormat.CompressedTextSkyCD.<version>.nupkg` from the
   [releases page](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/releases).
2. A `.nupkg` file is a ZIP archive: extract it and copy the files from `lib/net10.0/` (the plugin
   assembly and its `.deps.json`) into a new folder under your SkyCD plugin folder (set under
   **Options → Plugins → Plugin folder**).
3. Install **Legacy SkyCD Formats** the same way — without it the compressed format stays
   unusable.
4. In **Options → Plugins**, rescan the plugin folder if SkyCD does not pick the plugin up.

## Usage

1. In **Options → Plugins → Installed & Marketplace**, enable **Legacy SkyCD Formats** and then
   **SkyCD Compressed Text Format**.
2. Choose **File → Save catalog as** and pick **SkyCD Compressed Text Format** in the file-type
   list; name the file, for example `game-collection.cscd`. SkyCD writes the compressed catalog.
3. Choose **File → Open catalog**, filter for `.cscd` and open that file. The catalog appears with
   its folders, entries, properties and tags exactly as they were saved.
4. Keep working as usual: **File → Save catalog** writes the same `.cscd` file, so the compressed
   format stays the catalog's format until you save it somewhere else.

A `.cscd` file that was cut off mid-write is reported as a read error instead of loading a
half-empty catalog, and entries stored under an HTTPS address cannot be written to `.cscd` — rename
the entry or pick another format.

## Contributing

- Report bugs and request features through [GitHub Issues](https://github.com/SkyCD/SkyCD.Plugin.FileFormat.CompressedTextSkyCD/issues).
- To fix a bug or add a feature, fork the repository and open a pull request against `main`.
- Development setup: .NET 10; check out [SkyCD](https://github.com/SkyCD/SkyCD) at `main`
  under `.host/SkyCD` (or point the MSBuild property `SkyCDHostRoot` at that checkout);
  restore requires access to the SkyCD GitHub Packages feed.
- Build and test: `dotnet build SkyCD.slnx -c Release` and `dotnet test SkyCD.slnx -c Release --no-build`.

The original Visual Basic implementation remains in Git history and the historical releases.
This repository retains its [MIT license](LICENSE). The SkyCD source used in the plugin
is accompanied by its [copyright and license notice](THIRD-PARTY-NOTICES.txt).