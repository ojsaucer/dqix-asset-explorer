# Row ownership contract

A1 publishes this contract. A3 owns the pages and makes the fix. A1 owns the check that proves it.

## The rule

1. A page shows rows from the member the user opened, and from no other member.
2. A row carries the identity of its member: the package path, the member index and the member name. A
   row without that identity may not be added to a page.
3. Opening a member clears the page before it fills. A page never keeps the rows of the previous member.
4. A search, a filter or a page turn shows only rows of the current member.
5. When a member fails to open, the page is empty and says why. It does not keep the last good rows.

## Why

A page that mixes members shows a texture, model or sound under the wrong name. The user then exports
the wrong asset. That is a wrong answer, not a display defect.

## What A3 changes

- On open: clear rows, note, preview and the selected row; then bind rows to the opened member.
- Every list of rows is filled from one member only. No row survives an open.
- A row added by a secondary path (a search hit, an evidence list, a related member) states its member.

## What A1 checks

A gate suite fails when a page can show a foreign member's rows:

1. Open member A, then member B: the page holds only B's rows, and every row names B.
2. Open a member that fails: the page holds no rows.
3. Page turn and filter after two opens: no row names A.

The suite must fail on the current tree before A3's fix, and pass after it. Until A3's fix lands, row
ownership is open and the suite is not in the gate.

## State

Contract published 2026-12-12. A3's commit `97325a9` on `v1/04-shell` binds rows to their member. It
conflicts with A1's `Program.cs` changes today, so A2's shell replay is not yet taken. Blocker 1 stays
open until the fix is in the tree and the check is green.
