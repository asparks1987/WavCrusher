# WavCrusher site and documentation

The static GitHub Pages site starts at [index.html](index.html). It introduces the current Windows player, lossless WAV compression, verified recovery, and the free MIT-licensed project created by Aryn Mikel Sparks. [guide.html](guide.html) is the browser-friendly user guide and does not require Markdown rendering or JavaScript.

## Documentation map

| Need | Read |
|---|---|
| Play tracks, use the library, or manage playlists | [Player guide](PLAYER.md) |
| Compress files, create backup packages, or restore | [User guide](USER_GUIDE.md) |
| Understand verified status or source retention | [Archive safety specification](ARCHIVE_SAFETY_SPEC.md) |
| Troubleshoot or check license basics | [FAQ](FAQ.md) |
| Work with manifests and recovery | [Manifest specification](MANIFEST_SPEC.md) |
| Build or publish a release | [Release and packaging](RELEASE_AND_PACKAGING.md) |
| Review current and historical alpha notes | [Release notes](RELEASE_NOTES.md) |
| Read developer setup and codec measurements | [Developer guide](DEVELOPER_GUIDE.md), [float codec experiments](implementation/FLOAT_INTEGER_HEAD_EXPERIMENTS.md) |
| Follow a feature into the C# implementation | [Source map](../src/README.md) |

The user and player guides describe the current source build. The published release list determines what users can download. Requirements, design records, and experiment results may describe future or opt-in work; do not present those as standard features.

## Local preview

From the repository root:

```powershell
python -m http.server 8080 --directory docs
```

Then open `http://localhost:8080/`. The same buildless static files can be deployed from `/docs` on GitHub Pages with local styles and assets.

## Publishing checklist

- Direct readers to the [repository](https://github.com/asparks1987/WavCrusher) and [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases). Distinguish the current source tree from the features in each published installer.
- Keep official downloads free, recognize Aryn Mikel Sparks as the original developer, and explain that the [MIT copyright and permission notices](../LICENSE) travel with redistributed copies or substantial portions. Bundled WavPack has separate upstream notices.
- Keep the site free of project analytics, external fonts, and CDN assets.
- Qualify compression results and supported playback formats. Never call playback an archive integrity check.
- Explain the two source-removal paths separately: verified library replacement and opt-in cleanup after a verified backup package. Neither is on by default.
