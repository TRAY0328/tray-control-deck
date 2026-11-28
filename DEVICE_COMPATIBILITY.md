# Device compatibility

Nothing in this table has been verified on real hardware. It records what the build targets, what the code assumes,
and how each row will be verified.

| Target | State | Basis |
|---|---|---|
| Windows 11 x64 (Ryzen 5 7400F / RTX 5060 Ti / B650M-P) | **not verified (build target)** | `net10.0-windows10.0.19041` x64 self-contained; no run performed |
| Windows 10 1903+ x64 | not verified | DNS-SD API needs 1903+ (falls back to the built-in mDNS responder) |
| Windows ARM64, macOS | out of scope | — |
| Galaxy Tab S6 Lite (SM-P610/P613/P615/P619/P620/P625 …) | **not verified** | meets minSdk 29 (ships Android 10); layout and 5×3 grid designed for 2000×1200; actual API level/panel/SoC are read at runtime and shown in Settings |
| Android 10–16 tablets | not verified | targetSdk 36 |
| Android phones | not verified | layout is ratio based so nothing breaks, but the product is designed for a landscape tablet; the phone build uses a portrait flow grid |
| NVIDIA GPUs (NVML) | not verified | uses the driver's `nvml.dll` |
| AMD/Intel GPUs | partial | Windows GPU Engine counters (3D/Copy/Video) + LHM |
| External monitor brightness | conditional | needs a DDC/CI capable monitor |

## How each row will be verified

1. Install the 1.2.0 installer and both APKs on the machines above.
2. Run the T001–T095 checklist in [evidence/TEST_REPORT.md](evidence/TEST_REPORT.md).
3. For sensors, compare every value with the OS or the vendor tool and record the difference.
4. 24-hour soak: reconnect after sleep, Wi-Fi change, tablet rotation, engine restart.
5. Replace this table with the measured result and keep the failing rows failing until they pass.

Until then: the theme engine, the online hub and the Korean/English UI were checked statically and with headless
renders only ([docs/KNOWN_LIMITATIONS.md](docs/KNOWN_LIMITATIONS.md)).
