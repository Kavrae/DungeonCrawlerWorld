# Plan: Loading icons

**Status:** complete 2026-12-22, every check passed. Cut down that day: once the slow tabs were
fixed, nothing in the Workshop needed an icon, so the icon itself moved to the TODO item "Game flow".

## Outcome

| Wait | Time | Result |
|---|---|---|
| Opening Sheets or Sprites | over 4 s, now under 0.2 s | Fixed, no icon |
| Session rebuild after a save | about 0.3 s | No icon needed |
| Publish | under 0.1 s, its trial build 30 ms of it | No icon needed; the checks stay on the UI thread |
| Build and Play | several seconds | "Building..." now stays until the build ends |
| Map neighborhood preview | not timed | Keeps its own spinner, shown at once |
| Debug tab's report list | not timed | Keeps "(reading...)" in its title |
| Workshop start | about 1.5 s | Out of scope |
| Game start | 6.5 s and 15.7 s in two saved reports | Waits for "Game flow" |

Times are from a throwaway program over the source tree's content: Debug build, no graphics device, no mods. Drawing and
texture loads aren't in them. The publish was timed on a copy of master, changing one item.

## What was built

1. **A layout batch holds all of a parent's reaction to its children** (`Element.BeginLayoutBatch`), re-tiling included.
   Before, every row added or resized placed the whole list again. `RecordBrowserTab` adds and resizes its rows in
   batches. An element left with no children inside a batch drops its scroll range at once, so a refilled grid still
   starts from the top.
2. **A record identical to its master line isn't compared** (`ContentRecordDiff.Compare`). That took half a second the
   first time Sprites opened.
3. **A running build's status text never fades** (`WorkshopStatusLine`, `GameLauncher.RunningBuildStatus`). Another message
   shows over it for its 5 seconds, then it returns.

Tests: `LayoutBatchTests`, `WorkshopStatusLineTests`, `GameLauncherTests`.

## Checked (Workshop)

- Build and Play: "Building..." stays until the game starts, or the build fails or is stopped.
- Save something during the build: its message shows for about 5 seconds, then "Building..." returns.

## Decided, for "Game flow"

- Nothing for the first second, a spinner from 1 second, details from 5 seconds: a progress bar when the amount of work
  is known, else text. The icon goes at once when the work ends.
- One rule everywhere, so the neighborhood preview follows it too once the control exists.
