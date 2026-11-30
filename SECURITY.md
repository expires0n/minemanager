# Security policy

## Supported versions

Security fixes land on the latest `0.9.x` beta. Older builds are not supported.

## Reporting a vulnerability

Use **GitHub → Security → Report a vulnerability** (private advisory). Do not open a
public issue for an unfixed vulnerability.

Include the build version, Windows build, the exact action, and the smallest log
excerpt that shows the problem. Remove computer names, user names, serial numbers,
IP/MAC addresses and registry exports before attaching anything.

## What counts

- Elevation of privilege, arbitrary code execution or a TOCTOU window in a helper.
- A tweak that applies without a working undo path while claiming to be reversible.
- Unintended deletion outside the documented cleanup roots.
- Credential, token or personal-data exposure in logs, snapshots or reports.

## Design boundaries

MineManager runs elevated by design and changes machine-wide settings. It is not a
sandbox. It refuses to resolve executables from its own folder or `PATH`, protects
its generated PowerShell directory with an Administrators/SYSTEM ACL, and writes a
persistent log. Destructive actions require confirmation; Danger batches create a
restore point first when System Restore is available.

Do not run builds from untrusted sources. Verify the SHA-256 checksum and, when
present, the Authenticode signature of a release.