# Third-Party Notices

## WavPack

WavCrusher distributes and invokes WavPack as separate command-line executables. Aryn Mikel Sparks created WavCrusher; WavPack is a separate upstream project. The WavCrusher MIT license does not replace the licenses of its dependencies.

- Project: WavPack
- Upstream repository: <https://github.com/dbry/WavPack>
- Official site: <https://www.wavpack.com/>
- Pinned version: 5.9.0
- Upstream license: [WavPack license](third_party/wavpack/LICENSE)
- Source and checksums: [dependency metadata](third_party/wavpack/dependency.json)

Keep the unmodified upstream license with redistributed WavPack binaries. The MSI includes the tools and their license under `third_party/wavpack/`.

Distribution of WavPack does not imply that its authors endorse WavCrusher.

## .NET

WavCrusher uses Microsoft .NET. The runtime and libraries have their own licenses and notices. Self-contained publication must preserve the notices required by the exact runtime and NuGet packages shipped.

## NuGet and other dependencies

Before each release:

1. Generate an inventory/SBOM from the lock files and publish output.
2. Review every direct/transitive package license.
3. Include required notices/source offers.
4. Remove packages without a documented need or compatible redistribution terms.
5. Do not copy placeholder license text into release artifacts.

## Website assets

The static website serves its markup, styles, scripts, and visual assets from the repository. It has no remote fonts, icon libraries, analytics scripts, or CDN assets.
