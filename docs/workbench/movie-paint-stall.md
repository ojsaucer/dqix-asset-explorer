# The window that stops drawing: one diagnosis

`-MovieProbe` stopped after `frames shown:` in four of seven runs on 2026-12-11. The window showed no
error and the process stayed alive. The same symptom is reported for the Models capture path, so this
note records one cause that explains both.

## How it was caught

`tests/v1-01/Find-DqixMovieStall.ps1` starts the one file with `-MovieProbe`, waits for the log to stop
growing for 8 s after `frames shown:`, and then records the managed stack of the application process
with `dotnet-stack` (`%TEMP%\v1-01\stall\stack.txt`, full dump beside it). The stall reproduced on the
first attempt, on an otherwise idle machine.

## The stack

```
Dqix.Program.Main(string[])
Dqix.Program.Run(string[], bool, bool)
Dqix.Program.MovieProbe(string[], string)
System.Windows.Forms.Control.DrawToBitmap(Bitmap, Rectangle)
PInvokeCore.SendMessage(HWND, WM_PRINT, ...)
NativeWindow.WndProc / NativeWindow.Callback
System.Windows.Forms.Application+ThreadContext.OnThreadException(Exception)
System.Windows.Forms.Form.ShowDialog(IWin32Window)
System.Windows.Forms.Application.RunDialog(Form)
ThreadContext.RunMessageLoopInner(...)
Application+LightThreadContext.FPushMessageLoop(...)
PInvoke.WaitMessage()
```

## What it means

1. `DrawToBitmap` sends `WM_PRINT` to the player control.
2. The paint throws. `DqixMoviePlayer`'s reader thread replaced and **disposed** the bitmap while the
   UI thread was drawing it, so GDI+ refused the draw ("a generic error occurred in GDI+" family).
3. WinForms routes the exception to `Application.ThreadException`, which opens the error dialog
   **inside the `WM_PRINT` dispatch**. That dialog runs a nested message loop and waits for a person.
4. The window is off-screen by design in the probe, so nobody can answer. To the user: a hang.

So the UI thread was not blocked on a lock or on I/O. It was waiting in `WaitMessage` on a modal
dialog that a background thread's dispose had caused.

## The fix

- `DqixMoviePlayer` takes one short lock for the publish of a new frame **and** for `OnPaint`. The
  previous bitmap is disposed only after the swap, so a bitmap is never drawn and disposed at once.
- `-MovieProbe` sets `Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException)`
  before it creates a window, so a paint failure is reported as an exception and cannot open an
  invisible dialog. The player picture step is also guarded and names its failure.
- The same rule applies to any capture path: a headless or automated run must never let a thread
  exception turn into a dialog.

## Evidence after the fix

Six consecutive `-MovieProbe` runs from the one file, each with the same 99.67 s MP4: 0 stalls, and
`player.png` written every time. See the report of the turn that fixed it for the exact log.
