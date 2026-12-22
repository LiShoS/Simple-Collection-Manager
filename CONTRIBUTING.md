# Contributing to Simple Collection Manager

## Report a problem

Use the bug report template. Include the SCM version, Windows version, display scale, theme and the shortest steps that reproduce the problem. For an issue with import or media handling, make a small synthetic example. Remove personal folder names and titles from screenshots and logs. See [SECURITY.md](SECURITY.md) for sensitive reports.

## Propose a change

Describe the workflow and expected behavior before proposing a large feature. Keep each pull request focused. Include tests that fail before the fix and pass afterward. Explain any storage changes, how backups are affected and which checks you ran.

- Put persistence and catalogue rules in `src/Scm.Core`.
- Put Windows and WebView2 integration in `src/Scm.Desktop`.
- Keep frontend assets local under `src/Scm.Desktop/Web`. Register new embedded resources with the desktop host and update script order in `index.html`.
- Use generated fixtures under `tests`. Keep personal data, build products and machine-specific settings out of commits.

Follow the existing formatting and [development guide](docs/DEVELOPMENT.md). For UI changes, check both themes, narrow popups, keyboard controls and a populated catalogue. For Windows integration, run `Build.cmd` from an interactive desktop. List any untested platforms or workflows in the pull request.
