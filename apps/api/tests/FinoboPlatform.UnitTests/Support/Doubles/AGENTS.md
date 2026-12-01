# AGENTS.md — apps/api/tests/FinoboPlatform.UnitTests/Support/Doubles

The carve-out for the test doubles in this folder.

These placements are not free choices. Each is the kind of thing a later reader "tidies up".

- **Generic-arity siblings count as one type.** `tests/FinoboPlatform.UnitTests/Support/Doubles/RecordingLogger.cs`
  declares `RecordingLogger` and `RecordingLogger<T>`. They differ only in arity and mean nothing
  apart.
