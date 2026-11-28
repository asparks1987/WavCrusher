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
| Look up the older alpha | [v1.0.21a release notes](RELEASE_NOTES.md) |

The reference app is described by the user and player guides. Product requirements and architecture records may also contain historical designs or future goals; do not present those as shipped features.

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
- Keep source removal limited to the explicitly enabled verified-package workflow.
