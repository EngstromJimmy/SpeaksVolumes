---
name: edge-loopback-blocked-host
description: Trap on Jimmy's Windows host (2026-11-28) — Playwright/headless Edge gets ERR_CONNECTION_REFUSED on localhost/127.0.0.1 while curl/node reach the app; workaround with page.route on an https fake origin
type: reference
project: Reader
updated: 2026-11-28T18:46:05.964Z
---
On Jimmy's machine (Edge 158, Windows 11 arm64, 2026-11-28) headless Edge started by Playwright cannot open any loopback URL (localhost, 127.0.0.1, [::1]): ERR_CONNECTION_REFUSED, while curl and Node fetch get 200 and Edge reaches the internet. `--no-proxy-server`, `--disable-features=NetworkServiceSandbox` and running outside the tool sandbox did not help. The cause is outside the repo (security software or policy, unknown).
Workaround that works: `dotnet publish` the app, then in Playwright `page.route('https://reader.test/**', ...)` serve files from the publish wwwroot (index.html as fallback, application/wasm for .wasm, text/javascript for .js/.mjs). The fake origin must be https: Blazor WebAssembly asserts crypto.subtle, which needs a secure context. Used for Reader, see [[reader-round1-foundation]].
