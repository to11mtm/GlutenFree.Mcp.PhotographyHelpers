# Knowledge capture

Image jobs still happen in chat sessions. This page makes each one leave behind what the MCP server needs. Paste
prompt A into an image session. Use prompt B when a session hands the note-taking to a subagent.

Both prompts and the schema are also in Memorizer, as `ae0464d8-6151-4985-b074-004d5eb50aa9`. This file is the master
copy: change it first, then edit that memory to match.

## A. Session prompt

<!-- prompt-a -->
```
While you do this image job, collect notes for my .NET MCP server project (GlutenFree.Mcp.PhotographyHelpers).

Before you start: in Memorizer, get memory ce80e8af-8a51-465a-a908-d768ded79104 (the living design note), and
search for "image processing job record" to see earlier jobs. Reuse settings that worked. If Memorizer is not
available, tell me, and give me the notes in chat at the end.

While you work, keep: the goal; input facts (count, pixel size, format, timing); the steps in order with exact
commands and parameters, and why each value was chosen; measurements with units; what failed and why; how you
checked the result; output sizes and run times.

When I accept the result:
1. Store ONE new memory, archetype "record", relatedTo the note above, relationshipType "example-of". Title:
   "Image processing job record: <operation>, <input kind>, <main finding>". Tags: image-processing, mcp, dotnet,
   job-record, plus the operation and tools used. Say which MCP tool or parameter each finding implies, and mark
   every claim TESTED or PROPOSED.
2. Edit the living note only where this job changes its advice. Correct the old text; do not append a duplicate.
3. Tell me the memory id and anything that should become a repo doc or issue.

Never store photos, file or folder names, people, places, events, credentials or other personal details.
Write "35 portrait frames, 24 MP", not what they show.
```
<!-- /prompt-a -->

## B. Subagent prompt

The subagent does not see your conversation. Whatever you leave out is lost, so fill every line and write "unknown"
or "none" where that is the truth. Paste numbers and commands, not a summary of them.

<!-- prompt-b -->
```
Record one finished image-processing job in Memorizer, for a future .NET MCP server. You cannot see the job's
conversation. Use only the facts below. Do not guess: write "not recorded" for anything missing.

FACTS
- Goal and accepted result:
- Input (count, pixel size, format, timing, lens; no names or subjects):
- Steps in order, with exact commands and parameters:
- Why those values, and what else was tried:
- Measurements, with units:
- What failed, and why:
- How the result was checked, and the outcome:
- Outputs (format, size, frames, bytes) and run times, on which machine:
- Script paths you may read:
- Tested, versus only proposed:
- Which MCP tool or parameter this implies:

DO
1. Load the Memorizer tools (search_memories, get, store, edit). Get memory ce80e8af-8a51-465a-a908-d768ded79104.
2. Search "image processing job record" plus the operation. If this job is already recorded, stop and report its id.
3. Store ONE memory: archetype "record", type "reference", relatedTo that id, relationshipType "example-of", title
   "Image processing job record: <operation>, <input kind>, <main finding>", tags image-processing, mcp, dotnet,
   job-record, plus the operation and tools. Use one heading per fact above.
4. Do not edit the living note. List the exact changes you suggest to it.
5. Leave out file and folder names, people, places, events and credentials, even if they appear above.

REPORT: the new id, suggested edits to the living note, findings that should become a repo doc or issue, and gaps.
```
<!-- /prompt-b -->

Only the parent session edits the living note, so two agents never edit it at once.

## C. Record schema

<!-- schema -->
| Heading | What to write |
|---|---|
| Goal | The result wanted and the one accepted, in a sentence or two |
| Input | Count, pixel size, orientation, format, frame timing and breaks, exposure, focal length |
| Steps | In order, with exact commands |
| Parameters | Each value, its unit, and why that value and not another |
| Measurements | Numbers with units and the size they were measured at, such as "0.9 px at 1168 px short side" |
| Failures | What was tried, what happened, and the cause; say if the cause is a guess |
| Verification | The check, what would have counted as failure, and the outcome |
| Outputs | Format, pixel size, frames, bytes, run time, machine |
| Tool mapping | Which MCP tool or parameter each finding implies: existing, changed or new |
| Status | TESTED (it ran, and the result was seen) or PROPOSED, for every claim |
<!-- /schema -->

## D. Memorizer rules

- **Search first.** Try the operation, then the tool or algorithm. Update what exists; do not store a second version.
- **Two kinds of memory.**
  - One living design note, `ce80e8af-8a51-465a-a908-d768ded79104`, archetype `document`. It holds the current best
    advice. Edit it in place.
  - One `record` per job, linked to that note with relationshipType `example-of`. It says what happened that day, and is
    not edited later. If it was wrong, store a new record that says which one it corrects.
- **Tags.** Always `image-processing`, `mcp`, `dotnet`. Job records add `job-record`. Then the operation
  (`stabilization`, `apng`, `contact-sheet`) and tools (`opencv`, `ffmpeg`). Lower case, with hyphens. Reuse existing tags.
- **Titles.** Search relies mostly on the title, so put the operation, input and finding in it.
  Good: "Image processing job record: stabilization, 88 landscape frames, needs a cut at a 28 degree tilt jump".
  Bad: "Image notes 3".
- **When a finding moves to the repo:**

| Finding | Goes to |
|---|---|
| Changes a tool's inputs, outputs or defaults | `docs/design.md`, and an issue for the code |
| Seen in two or more jobs, or proven by a test | `docs/design.md` |
| A defect, or a missing feature that a job needed | An issue |
| A better algorithm that ran | `reference/python`, with a test on generated images |
| Seen once, or only proposed | Stays in Memorizer |

After it moves, replace the detail in the living note with a pointer to the repo, so there is one source.

## E. Privacy

Nothing in Memorizer or this repo may contain:

- photos, crops, contact sheets, rendered frames or animations
- faces, people's names, or descriptions of who or what is in the pictures
- places, events, GPS data, camera serial numbers, or folder and file names that reveal any of these
- passwords, keys or tokens

Pixel sizes, counts, timings, settings and lens data are fine. If a picture is needed to explain something, generate one.
