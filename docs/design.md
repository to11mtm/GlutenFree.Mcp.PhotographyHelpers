# Design

Only `probe_sequence` exists in .NET. Everything else here is **proposed** unless it says tested.

## Architecture

```
Claude  <-- stdio -->  BurstImage.McpServer  -->  BurstImage.Core  -->  ffmpeg, gifski (separate processes)
                       tool contracts, jobs       image code, path checks
```

- **Core** has no MCP code, so tests and a future command-line tool can use it directly.
- **McpServer** maps tool calls to Core and holds jobs.
- It runs on the user's PC, so originals are read at full resolution and never uploaded. A tool result that Claude
  reads, such as a preview, does leave the PC.

## Tools

| Tool | Inputs | Returns | State |
|---|---|---|---|
| `probe_sequence` | `folder`, `pattern?`, `expected_count?` | per frame: file, size, completeness, capture time, gap, exposure, f-number, ISO, focal length; overall: `ready`, median gap, `breaks_before`, warnings | exists |
| `contact_sheet` | `folder`, `pattern?`, `columns?` | path of a numbered sheet with gaps marked | proposed |
| `track_camera` | `folder`, `static_top` (0 to 1), `focal_mm?` | `tracking_id`, residuals per frame, unlinked frames, path table | proposed |
| `plan_stabilization` | `tracking_id`, `keep_fraction` = 0.90, `cuts` = [], `loop` = false | `plan_id`, max acceleration before and after, crop violation | proposed |
| `render_frames` | `plan_id`, `short_side`, `output_folder` | frame paths, edge-gap pixel count | proposed |
| `encode_animation` | `frames_folder`, `format` (apng, gif), `fps`, `size?`, `quality?`, `output_file` | path, bytes, frame count | proposed |
| `verify_animation` | `file`, `frames_folder` | frame count, delay, loop flag, size, largest pixel difference | proposed |
| `job_status`, `job_cancel` | `job_id` | state, progress, result or error | proposed |

`plan_stabilization` should suggest cuts and warn about loops, but let the caller decide:

- Turn `loop` on only when the first and last frames aim nearly the same way. Otherwise the loop point is a cut.
- A tilt change of about 28 degrees between frames cannot be smoothed and needs a cut. Slower, deliberate tilt should stay.
- The virtual focal length is the median of the per-frame estimates.

## Long-running jobs

Rendering and encoding take tens of seconds or more, which may exceed a client's tool timeout.

- Slow tools wait a few seconds. If the work is not finished they return a `job_id`, and the caller polls `job_status`.
- This uses ordinary tools on purpose. The SDK's own Tasks feature lives in a separate package,
  `ModelContextProtocol.Extensions.Tasks`, needs protocol 2026-07-28 on both sides, and has
  [no fallback for older clients](https://csharp.sdk.modelcontextprotocol.io/v2/concepts/tasks/tasks.html).
  Reconsider once the clients in use support it.
- Run one heavy job at a time. Cancelling stops the child process and deletes only that job's temporary files.
- Cache tracking by file names, sizes, modified times and settings, so a new size or frame rate does not track again.

## File safety

- Roots come from `--root` at startup. MCP's own Roots feature is
  [deprecated](https://modelcontextprotocol.io/specification/2026-07-28/changelog) in favour of server configuration.
- Links are resolved before the check, so a link inside a root cannot lead out of it (tested on Linux).
- Originals are opened read only. Outputs and working files may not go in the source folder.
- Outputs are written to a temporary name and renamed when complete. If the target exists the tool fails, unless the
  caller passes `overwrite: true`.
- ffmpeg and gifski are started with an argument list, never through a shell.
- `probe_sequence` does not read GPS, owner or serial-number tags.

## Dependencies

Looked up on 2026-12-23 on the linked pages. No NuGet package was downloaded or tried.

| Need | Choice | Version | Licence |
|---|---|---|---|
| MCP | [ModelContextProtocol](https://feed.nuget.org/packages/ModelContextProtocol) | 2.5.0 | Apache-2.0 |
| Vision | [OpenCvSharp4](https://www.nuget.org/packages/OpenCvSharp4), with `OpenCvSharp4.Windows` | 4.14.0.20261127 | Apache-2.0 |
| EXIF | [MetadataExtractor](https://www.nuget.org/packages/metadataextractor) | 2.10.0 | Apache-2.0 |
| Solver | Own sparse Gauss-Newton; [MathNet.Numerics](https://www.nuget.org/packages/MathNet.Numerics) for linear algebra | 5.0.0 (2022); 6.0.0-beta2 (2025) | MIT |
| Solver, alternative | [CSparse](https://feed.nuget.org/packages/CSparse), sparse Cholesky | 4.4.1 | LGPL-2.1 |
| GIF | [gifski](https://docs.rs/crate/gifski/latest), as a process | 1.34.0 | AGPL-3.0 or later, or commercial |
| APNG | [ffmpeg](https://ffmpeg.org/download.html), as a process | 9.1 | [LGPL-2.1 or later; GPL if built with GPL parts](https://www.ffmpeg.org/legal.html) |

- **Do not bundle gifski or ffmpeg.** The user installs them and the server finds them on PATH or by a setting. Bundling
  gifski would bring AGPL duties. This is a reading of the licence pages, not legal advice.
- **SDK version.** Version 2 of the C# SDK
  [accepts the older `initialize` handshake](https://devblogs.microsoft.com/dotnet/announcing-v20-of-the-official-mcp-csharp-sdk/),
  so moving to it should not lose older clients. Our temporary layer knows only that handshake.
- **MAGSAC.** OpenCvSharp [lists `USAC_MAGSAC`](https://shimat.github.io/opencvsharp/api/OpenCvSharp.HomographyMethods.html).
  The current method does not need it, as it runs its own RANSAC on a rotation.

Not verified: that OpenCvSharp's SIFT and Lanczos warp match Python's results; how MathNet's sparse solvers perform here;
and the ffmpeg command on version 9.1 (it was run on 6.1.1).

## Processing method

The method, settings and measurements are in the Memorizer note `ce80e8af-8a51-465a-a908-d768ded79104`. Working code is in
`reference/python`. Results from five bursts (35, 10, 10, 88 and 14 frames, portrait and landscape):

- Every frame was linked. Median residual was 0.7 to 1.5 px at 1168 px short side.
- Keeping 90% of the frame, the largest yaw acceleration fell from 39 to 0.3, 154 to 29, 42 to 0, 286 to 49 and 111 to
  0.8 px. No edge gaps.
- Sparse least squares with penalty weights 1, 5, 30, 200 solved 88 frames in seconds. L-BFGS with numeric gradients was too slow.
- Lossless APNG at 1620x1080 took about 2.1 MB per frame.
