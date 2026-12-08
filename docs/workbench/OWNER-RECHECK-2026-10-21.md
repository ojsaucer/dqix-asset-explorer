# Owner recheck — failed rows only

Use this after a **new** identified bundle is built from the corrected tree. The
earlier `human-review-20261021-123246` bundle does **not** contain the owner-finding
fixes, so its results stay attached to that build ID only.

Keep the same procedure, display settings, and reporting style as the first review
so results stay comparable. Send the same feedback template, adding the build ID.

## Rows to recheck

| ID | What changed | What to verify |
| --- | --- | --- |
| H4a | Ctrl+5 no longer crashes when the optional font package is absent. | Press Ctrl+5. The Fonts section must open and explain that the optional package is not installed, with no rows and no error dialog. Ctrl+1/2/3/4/6 must still work, and the app must stay usable. |
| H4b | Closing the loading window during startup is now treated as a cancellation, not a failure. | Not required for this recheck. If startup is interrupted, no error dialog or failure report should appear. |
| H2a | Ctrl+Backspace deletes the previous word in a text field. | In the search box, type two words and press Ctrl+Backspace. The last word must be removed, with no `\u007f` character and no visible oddity. Repeat with a selection. |
| H2b | Sprite baseline was raised so the previously reported 4x rate is now Normal (1x); speed range extends to 8x. Model playback is unchanged. | Compare Sprites at 1x/Normal, 4x and 8x. The new 1x should feel like the old build's 4x; 8x should be twice the new Normal. Describe whether the steps move distinctly faster and whether any animation still looks stalled/too slow. Models were reported good; only report a new model issue if one appears. |
| H3a | Model viewport resizes/refits. Default DS-screen upscaling now fits below 256x192 using nearest-neighbor downscale instead of clipping the fixed image. | Resize the window and drag splitters with a model selected, especially when the visible viewport is under 256x192. The model/screen should stay centered and visible, with no crop or jump. Also test full-surface mode if you normally use it. |
| H3b | Scene/area preview failures now report a cause instead of a generic GDI+ error, and a thumbnail-cache failure no longer discards valid scene geometry. | Open the scene/area window from Maps or Models. Report exactly what appears: models, an explicit reason, or a new message. Include the message text verbatim. |
| H5 | **Explain it simply** now provides a separate shortest/first-time explanation mode, while **Show concepts and limits** preserves detailed text. | Open Guided help, choose Explain it simply, and read it as if you had never used the tool. Is every step clear? Does it still say a guess is a guess, a citation is not proof, and Reviewed is local only? Switch to details and report exact confusing phrases. |
| H7 | **Show review history** appears before the long selected-asset label and beside the local Review action; it jumps to **Evidence and local review history** for the selected proposal. | Reopen your existing project, select the reviewed proposal, press Show review history, and confirm the reviewer, rationale and timestamp are visible and understandable. Report whether you find the action without help. |
| DPI | Section labels are re-measured when the font or display scale changes. | Repeat at real 150% and 200% (restore your setting afterwards). Report whether the far-left labels are clipped and whether the layout refreshes without opening Models first. |

## Rows to skip or note

- H1 startup, H6 close/Cancel, and the import round trip: unchanged by this work.
  H8 is still optional; only run it if you want to complete it.
- The old preview/library strip artifact: still unconfirmed. Report it if you see it.
- Screen reader: only if you use one; otherwise note it as untested.
- Second-person research review: still a separate activity.

## Keep the same reporting rules

- Report **Pass / Fail / Skipped** per row; do not guess a Pass.
- Give exact clicks/keys, the expected result, the actual result, and any message
  text verbatim.
- Attach a screenshot or short recording for layout, clipping, or repaint problems.
- State the build ID, Windows version, resolution, display scale and monitor count.
- Do not send ROMs, extracted assets, cache folders or unreviewed diagnostic dumps.
- If something looks wrong but you are unsure, describe the observation and mark it
  Fail or Skipped rather than assuming a cause.
