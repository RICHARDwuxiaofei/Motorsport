# Public contributions

Use a repository-local GitHub noreply identity. Install Python 3.11+ and Gitleaks 8.30.1 from the [official release](https://github.com/gitleaks/gitleaks/releases/tag/v8.30.1), verifying the archive against its published digest. Put Gitleaks on PATH or use the project-local tool directory.

```sh
git config --local core.hooksPath .githooks
git diff --cached --name-status
git diff --cached
python tests/docs.py
python scripts/public_check.py staged
python scripts/public_check.py history
```

Review the staged changes before committing. The hooks check source paths, credentials, noreply metadata and dependencies. The push hook checks the full history, including deleted files. Verify the license and provenance of each new dependency.

For UI images use `node src/Web/e2e/browsers.mjs --capture` after building. The browser suite captures the synthetic Demo into `.local/ui-review` with hardware counters hidden. The WPF executable supports `--screenshot` followed by an output file path. That preview uses defaults, stays offline and leaves user preferences untouched. Inspect every image visually, including the Demo or preview label. Check PNG metadata before adding the reviewed SHA-256 to `docs/screenshots/reviewed.json`. Run `python tests/docs.py` after updating links or screenshots.

The GitHub Actions workflow is manual. Select the intended revision on the Actions page. It initializes a SHA-256 repository, fetches full history and verifies the requested commit before building. The optional SimHub SDK is excluded from CI.

Keep SDKs, game files, personal data, machine settings, local paths, telemetry, exports and recordings out of the repository and issue tracker. Report a leak privately, stop publication and revoke exposed credentials. Obtain maintainer permission for any history repair. Project terms are defined in [LICENSE](LICENSE) (`MITNC-1.0`).
