# Staged compilation (2026-12-24)

GameShell runs with .NET's tiered compilation on (`TieredCompilation` in `GameShell.csproj`): a method is compiled quickly at
its first call, and again, fully optimised, on a background thread once it is called often. With it off, every method is
compiled fully optimised at its first call, on the thread that called it, and never again.

**Measured** (Release, seed 1, map 3072; off is the baseline `post-drift-cleanup`, on is the same code with the setting
changed; medians, one world).

| | Off | On |
|---|---|---|
| Headless, frames 600-3600, average (5 runs) | 1.284 | 1.159 (-10%) |
| Headless, frames 600-3600, worst | 8.5 | 4.9 |
| Headless, frames 9000-12000, average (2 runs) | 1.156 | 0.905 (-22%) |
| Headless, frames 1-599, total | 1123 | 2110 |
| Windowed, frames 600-1500, average of the whole frame (3 runs) | 2.15 | 1.82 (-15%) |
| Windowed, frames 600-1500, worst simulation / draw | 8.5 / 0.7 | 4.2 / 6.9 |
| Windowed, frames 1-600, average of the whole frame (3 runs) | 3.63 | 3.51 |
| Windowed, frames 1-600, worst simulation / draw | 239 / 135 | 160 / 71 |

All in ms. The cost is the first frames run headless, which take twice as long because they run on the quickly compiled code;
windowed, at 60 fps, they don't. One draw of 6-7 ms appears in frames 600-1500, within the budget; its cause wasn't traced.

**Compiling ahead of time was tried and not kept** (ReadyToRun over the six engine and game assemblies). Alone it is slower
for the whole session: 1.46 against 1.18 with neither, frames 600-3600, and still 1.46 against 1.13 by frame 9000. Together
with tiered compilation it starts best (first frame 100 ms against 159) but is slower than tiered compilation alone headless
(1.48 against 1.06, then 0.98 against 0.90 once settled) and no faster windowed. Its best form also needs crossgen2's
`--inputbubble` with reference assemblies, which its own help calls unsupported.

**Comparing builds:** a build from before this setting differs by it alone, so a change is measured against a baseline saved
since.
