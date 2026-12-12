# Scaling and start times, 2026-12-12

## The scaling check

`-ScaleProbe -Workspace <ws> -CheckpointPath <checkpoint>` opens the window far off screen, then lays
it out at 100, 125 and 150 percent. A display setting scales the window as well as the text, so the
window grows with its controls, as it does on a real screen. For every page it measures every visible
control and counts three faults:

- **clipped**: the control cannot grow and is smaller than the size its own content asks for;
- **outside**: the control's box is not inside the window, and no scrollable panel holds it;
- **overlap**: two hand-placed controls in one parent share space.

A control below the fold inside a panel the user can scroll is counted as `scrollable`, not as a fault.

```
SCALE 1.0  all fifteen pages   clipped=0 outside=0 overlap=0
SCALE 1.25 all fifteen pages   clipped=0 outside=0 overlap=0
SCALE 1.5  all fifteen pages   clipped=0 outside=0 overlap=0
SCALE CHECKS: 0 finding(s)
```

### What the check found, and the fix

1. **Audio, Text and Fonts overflowed after scaling.** Their buttons and lists sat past the window edge
   with no way to reach them: at 150 percent the Audio export buttons were at x=2017. Those pages now
   scroll (`AutoScroll` on the page), so every control stays reachable.
2. **All Files at 150 percent** pushed its lists and its preview past the bottom edge. The page now
   scrolls too; 7 controls moved from `outside` to `scrollable`.
3. **Overview had five overlaps at 125 percent.** The summary showed the shared "Choose export folder"
   button under its own section buttons. The summary saves nothing, so it now hides both export
   controls; 46 controls measured, no overlap.

## Start times, five runs

`-StartProbe` opens the same workspace five times in one process. Five separate runs of the whole
program give five cold numbers and twenty warm numbers.

```
cold (first open in a new process): 5463 4560 5990 6116 4713 ms
    median 5463 ms, range 4560 to 6116 ms
warm (the next four opens, all twenty): 3523 to 5885 ms
    median 4796 ms
```

The earlier single shots in this session read 7.2 to 10.7 seconds cold and 4.8 to 7.3 warm. The
spread comes from what else the machine is doing, the disk cache being cold or warm for the cache file,
and the catalog read that every open repeats: a warm open is not free, because it still reads and
parses the same 268 rows. The number does not measure the window's paint time; it measures the open
call alone.

## Audit after these changes

```
AUDIT: 15 pages, 543 working, 98 disabled, 3047 hidden, 0 problem(s)
COLD START: 7282 ms    WARM START: 6784 ms (second open, 268 rows)
```

## Still one-workspace-deep

Every number comes from the prepared workspace `b-7cba6c682658` on this machine. The scaling check
measures one window size per setting (the window's own default), not a user-resized window; the Fonts
and Symbols pages are measured while their optional package is missing; and all timings are from this
one disk on this one machine while other work ran.

## Not done

The per-type viewer control sets (models, textures and sprites, audio, movies, maps, text and tables,
archives and unknown files) are not added or checked yet.
