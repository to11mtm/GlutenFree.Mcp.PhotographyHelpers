# Interview prompt

Open Claude Code in the root of this repo and paste the block below. It makes Claude ask about the open decisions
before it writes code, then records the answers in `docs/decisions.md`.

```
This repo is the start of a local .NET MCP server for photography jobs. The first job turns burst
photos into stabilized animated PNGs and GIFs. I want you to interview me about the open
decisions before you write any code.

Read first:
- CLAUDE.md, README.md, docs/design.md, docs/roadmap.md, docs/knowledge-capture.md
- Memorizer memory ce80e8af-8a51-465a-a908-d768ded79104 (living design note: what worked,
  settings, gotchas). If Memorizer isn't available, tell me and carry on from the docs.

Then check the current state: git status and remotes, the .NET SDK version, whether nuget.org
is reachable, and whether the build and tests pass on this machine. They have only been run
on Linux with generated images. Give me a short summary, including anything in the docs that
looks wrong or outdated.

Already decided: the repo name (GlutenFree.Mcp.PhotographyHelpers) and the licence (Apache 2.0).

Then interview me:
- Ask 1 to 3 related questions at a time, most consequential first, and wait for my answers.
- For each, give the realistic options, your recommendation and why, and what it would cost to
  change later.
- Don't ask what you can find out from the repo, the docs or a quick search.
- If my answers conflict, or you think I'm making a mistake, say so.
- If I say "you decide", choose, and record it as your decision.

Cover at least:
1. Scope: who will use it (just me, or others), what version 1 must do, and what is out.
2. Code names: whether to rename the BurstImage.* projects and the burst-image-mcp program to
   match the repo, before more code depends on them.
3. Platform: Windows only or cross-platform, target .NET version, and how it gets installed.
4. Moving from the temporary protocol code to the official ModelContextProtocol package, and
   from the console test runner to a real test framework.
5. Imaging: OpenCvSharp or an alternative, which solver to use, and whether the Python scripts
   stay as the reference that the .NET results are tested against.
6. External programs: whether ffmpeg and gifski are found on PATH, configured or bundled. gifski
   is AGPL, so check what bundling would mean for an Apache 2.0 repo.
7. Tool design: a few high-level tools or one per step, how long jobs report progress and get
   cancelled, and how previews get back to the model.
8. Files and safety: allowed root folders, where outputs and scratch files go, and what happens
   when an output already exists.
9. Defaults: lossless APNG is the main output, with a GIF as the smaller sharing copy. Settle
   the default resolution, crop amount, frame rate and file size limits.
10. Future jobs: which other photography work this should support (for example raw flicker-banding
    removal), and whether that changes the architecture now.

When we're done:
- Show me a summary of the decisions and anything still open, and let me correct it.
- After I approve it, record the decisions with their reasons in docs/decisions.md, update
  design.md and roadmap.md to match, and commit on a branch. Don't push.
- Update the living note in Memorizer only where its advice changed, following
  docs/knowledge-capture.md. No photos, names, places or event details in either.
- Propose the first milestone as a short plan, and wait for my go-ahead before coding.
```
