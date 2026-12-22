# Code Signing Policy — Mehnex FPS Boost Center

This project is open source under the MIT License and hosted at https://github.com/mehnes29/Mehnex-FPS-Boost-Center.

- **Signing Service:** Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).
- **Team Roles:**
  - **Authors / Committers:** Project maintainers (`mehnes29`).
  - **Reviewers & Approvers:** Project maintainers (`mehnes29`).
- **Build & Signing Process:** All official release binaries (`KontrolPanel.exe`, `KontrolPanel_Setup.exe`) are built reproducibly via GitHub Actions from the `main` branch and signed strictly from verified CI artifacts.
- **Privacy Policy:** This application runs locally on Windows and does not collect, transmit, or sell any personal user telemetry or data. Network requests are strictly limited to user-initiated diagnostics (ping/DNS), optional official dependency downloads (PawnIO/OpenRGB), and GitHub Releases update checks.
