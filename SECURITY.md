# Security — PulseBeat

## Website (XSS protection)

The site in `docs/` is static and applies these rules:

- **Strict CSP policy** in `index.html`: `default-src 'self'`, `script-src 'self'`,
  `style-src 'self'`, `object-src 'none'`, `base-uri 'self'`, `form-action 'self'`.
  No inline script or style, no external code.
- **No `innerHTML`**: the JavaScript (`docs/assets/app.js`) writes only with
  `textContent` and changes attributes with `setAttribute`.
- **Checked links**: a URL read from a `data-url` attribute is accepted only if it is
  `https://`, on host `github.com`, in repository `CypherDev121/pulsebeat`. Otherwise the
  fallback link is used.
- **HTML escaping**: all visible text is written in the HTML (no content from a user or a URL).
- **`rel="noopener"`** on all external links.
- **Limited referrer**: `Referrer-Policy: strict-origin-when-cross-origin`.

## Desktop app

- The installer extracts the archive into `%LOCALAPPDATA%\Programs\PulseBeat` only.
  Each extracted path is checked to block "zip slip" (writing outside the target folder).
- The installer does not ask for administrator rights (`asInvoker`).
- The Rust core validates all beatmap data (UTF-8, finite numbers, 10000 notes max,
  positions between 0 and 1). An invalid input returns `-1`.
- The C API checks null pointers before each access.

## SmartScreen warning (Windows)

Windows may show "Windows protected your PC" with "Unknown publisher" when you run
`PulseBeat-Setup.exe`. This is not a virus: the executable is not digitally signed.
Released versions (up to v0.2.2) are not signed.

- To install: click "More info" then "Run anyway".
- To check the file: compare its SHA-256 hash with the `SHA256SUMS.txt` file attached to the
  GitHub release (`certutil -hashfile PulseBeat-Setup.exe SHA256`).
- To remove the warning for all users: you need a code signing certificate (OV or EV, bought
  from a trusted authority, with identity verification). A self-signed certificate or a
  license is not enough: Windows does not trust it.
- The build signs the executables automatically when `PB_SIGN_CERT` (path to the `.pfx` file)
  and `PB_SIGN_PASS` (password) are set, or when `PB_SIGN_THUMBPRINT` (thumbprint of a
  certificate on a USB token / Windows store) is set. It uses `signtool.exe` with SHA-256
  timestamping. Check the result with `Get-AuthenticodeSignature dist\PulseBeat-Setup.exe`.
- The MIT license changes nothing for SmartScreen or UAC: it only gives rights on the code.

## UAC (administrator rights)

- The installer and the game use the `asInvoker` level: they install into `%LOCALAPPDATA%`
  and do not need administrator rights.
- To run as administrator: right-click `PulseBeat-Setup.exe` then "Run as administrator".
  Windows asks for UAC approval. The program does not request elevation automatically.

## Report a vulnerability

Open a private "Security advisory" at
<https://github.com/CypherDev121/pulsebeat/security/advisories/new>.
Do not open a public issue for a vulnerability.
