# Rules for coding sessions in this repo

- Read `docs/design.md` before changing a tool contract, and `docs/roadmap.md` before choosing work.
- Search Memorizer for `burst image mcp` first. The living design note is `ce80e8af-8a51-465a-a908-d768ded79104`.
  Record what you learn by the rules in `docs/knowledge-capture.md`.
- Never commit photos, frames, contact sheets or animations, or names, faces or places from them. Tests generate their own pictures.
- Originals are read only. Never overwrite an output unless the caller asked for it. Check every path with `AllowedRoots`.
- stdout carries protocol messages only. Log to stderr.
- A .NET step is done when it matches `reference/python` on a synthetic burst within a stated tolerance.
- Mark claims as tested or proposed. Do not commit C# that has not been compiled and tested.
- Before a commit: `dotnet build` (warnings are errors), then `dotnet run --project tests/BurstImage.Tests`.
- The repo is Apache 2.0. Do not change the licence or add a copyleft dependency; those are Andrew's decisions.
