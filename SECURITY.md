# Security and Data-Safety Policy

## Supported versions

WavCrusher is in alpha. Report issues against the current `main` source or identify the exact tag and installer where you saw the problem. Check [GitHub Releases](https://github.com/asparks1987/WavCrusher/releases) for published builds; draft artifacts are not public releases. No stable support window is announced.

## Sensitive issue classes

Please treat these as private/coordinated reports when a contact channel exists:

- Any path that modifies/deletes source files.
- Path traversal or reparse-point containment escape.
- Shell/argument injection.
- Bundled-tool hash/version bypass.
- Unverified or lossy data reported as Verified.
- Existing destination overwrite.
- Malicious manifest leading to out-of-root write or resource exhaustion.
- Release/update supply-chain compromise.

## Reporting

Use the repository's private vulnerability reporting option if enabled, or contact the maintainer listed in the application's **About** dialog. Do not post unredacted paths, private audio, or details of a possible source-removal flaw in a public issue.

A useful report includes:

- Affected version/commit and OS.
- Minimal reproducible folder/manifest/fixture.
- Exact expected vs actual behavior.
- Whether source or archive bytes changed.
- Logs with sensitive paths redacted.
- Proposed severity and disclosure constraints.

Do not send private or copyrighted recordings when a generated fixture can reproduce the issue.

## Response goals

The project should acknowledge promptly, preserve evidence, reproduce safely, assess archival impact, and coordinate a fix/advisory. Exact timelines will be published once maintainers and release operations exist.

## Scope notes

WavCrusher protects against application-level accidents and hostile local inputs within its threat model. It cannot protect data from a fully compromised administrator/kernel, malicious firmware, physical loss, or lack of redundant copies.
