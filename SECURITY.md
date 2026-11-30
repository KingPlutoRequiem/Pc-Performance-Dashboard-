# Security Policy

## Local-Only & Privacy Commitments

- PC Performance Dashboard performs **all hardware, process, and gaming telemetry locally** on your machine.
- The application **does not transmit** hardware specs, logs, or usage analytics to any external server.
- All configuration and logs are stored locally in `%LocalAppData%\PcPerfDashboard\`.

## Administrator Privileges & UAC

- The application manifest specifies `asInvoker` so it runs as a **Standard User** by default.
- Elevation is only requested on demand when the user clicks **Run as Administrator**, using the standard Windows `ShellExecute` `runas` verb so Windows UAC displays its native consent prompt.
- The application never bypasses UAC, stores credentials, or executes arbitrary commands with elevated privileges.

## Reporting a Vulnerability

If you discover a security issue (such as unsafe privilege handling, arbitrary path/command execution, or dependency vulnerabilities):

1. **Do not** open a public GitHub issue with exploit details.
2. Use **GitHub Private Vulnerability Reporting** (Security tab -> *Report a vulnerability*) or contact the repository maintainer directly.
3. Include steps to reproduce, affected version, and Windows version.

We aim to acknowledge reports within 72 hours and coordinate a fix before public disclosure.
