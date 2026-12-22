# Public contributions

Use a repository-local GitHub noreply identity. Install Python 3.11+ and Gitleaks 8.30.1 from the [official release](https://github.com/gitleaks/gitleaks/releases/tag/v8.30.1), verifying the archive against its published digest. Put Gitleaks on PATH or use the project-local tool directory.

```sh
git config --local core.hooksPath .githooks
git diff --cached --name-status
git diff --cached
python scripts/public_check.py staged
python scripts/public_check.py history
```

Review changes before committing. The hooks require an allowlisted source tree, redacted credential scanning, noreply metadata and reviewed dependencies. The push hook checks every local commit, including deleted files. Manually review the text and provenance of each dependency and every screenshot. Only synthetic, visibly labelled dashboard captures may be included. Add their reviewed SHA-256 values to the screenshot manifest.

Keep SDKs, game files, personal data, machine settings, local paths, telemetry, exports and recordings out of the repository and issue tracker. Report a leak privately, stop publication and revoke exposed credentials. Obtain maintainer permission for any history repair. No project license has been selected.
