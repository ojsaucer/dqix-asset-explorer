# Handoff: the window that stops drawing (for the viewer owner)

One page. The full stack is in `movie-paint-stall.md`; this note is what to apply to the Models capture
path. I did not touch `DqixTextureViewer.cs`.

## What blocked

The UI thread was not waiting on a lock, not on disk. Its stack, taken with `dotnet-stack` while the
movie probe was stalled on an idle machine:

```
Program.MovieProbe → Control.DrawToBitmap → SendMessage(WM_PRINT)
→ Application+ThreadContext.OnThreadException
→ Form.ShowDialog → RunMessageLoopInner → FPushMessageLoop → PInvoke.WaitMessage()
```

`DrawToBitmap` sends `WM_PRINT`. The paint threw, WinForms sent the exception to the thread-exception
handler, and that handler opened the **error dialog inside the `WM_PRINT` dispatch**. The dialog runs a
nested loop and waits for a click. Any window that is off-screen, or any automated run, waits for ever.
The user sees a window that stops drawing.

The paint threw because a background frame thread disposed the bitmap while the UI thread was drawing
it. Reproduction: 4 of 7 `-MovieProbe` runs before the fix.

## The two changes

1. **Never dispose a picture under the paint.** `DqixMoviePlayer` swaps the newest frame and disposes the
   previous one under one short lock, and `OnPaint` draws under the same lock. For the Models capture
   path, the same rule holds for any `Bitmap`, thumbnail or captured surface: one lock (or one
   ownership rule) around "publish the new one" and "draw the current one".
2. **No dialog in a run that has no person.** Before the first window is created, a headless or
   automated mode calls `Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException)`,
   and the capture step catches and names its own failure. A thread exception must never become a
   message box in a run that no one is watching.

## Evidence after the two changes

Six consecutive `-MovieProbe` runs from the one file, same input, idle machine: **six finished, zero
stalls, `player.png` written every time** (7,636 B), each with the identical MP4 (6,904,431 B,
00:01:39.67). The suite `tests/v1-01/Test-DqixMovieOneFile.ps1` grades the export and reports the
picture step; it no longer needs a timeout.

## How to check the Models fix

Run the capture that stalled, capture a stack if it stalls again, and look for the same three frames:
`DrawToBitmap` or `SendMessage`, `OnThreadException`, `ShowDialog`. If `ShowDialog` is absent, this
cause is gone and any remaining stall is a different one.
