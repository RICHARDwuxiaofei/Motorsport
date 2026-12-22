## Summary

Describe the change and the problem it solves.

## Verification

- [ ] `.\Build-NagiMotorsport.ps1` passes (Web build, Server build, `tests/Checks`)
- [ ] `node tests/service.mjs` passes
- [ ] `npm --prefix src/Web run test:e2e` passes (for UI changes)
- [ ] `python scripts/public_check.py staged` and `python scripts/public_check.py history` pass

## Public Repository Safety Checklist

- [ ] No private configs, credentials, API keys, emails, or absolute local paths
- [ ] No real telemetry recordings, databases, game logs, or proprietary SDK/DLL files
- [ ] Any new dependencies and licenses are documented in `docs/dependencies.md`
- [ ] Any added screenshots are visibly labelled DEMO, metadata-stripped, visually reviewed, and listed in `docs/screenshots/reviewed.json`
