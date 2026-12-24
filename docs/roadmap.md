# Roadmap

Each milestone ends with something usable. Only milestone 0 is done.

**0. Start (done).** `probe_sequence`, a temporary stdio layer, tests, Python reference scripts, docs.

**1. Official packages.** On a machine that reaches nuget.org:
- Replace `StdioServer.cs` with the `ModelContextProtocol` package. Keep `ProbeSequenceTool`'s name, schema and output.
- Move the tests to a normal test framework.
- Decide whether `MetadataExtractor` replaces the small EXIF reader. Compare both on the same files first.
- Build and test on Windows, and try the server from Claude Code there.

**2. Contact sheet.** `contact_sheet`, using OpenCvSharp. This proves that the native library loads on Windows.

**3. Encode and verify.** `encode_animation` and `verify_animation` around installed ffmpeg and gifski. Useful at once,
because the Python scripts can supply the frames. Add jobs (`job_status`, `job_cancel`) here, as encoding is the first slow step.

**4. Render.** `render_frames` from an existing `cam.csv`. Compare with `rend.py`, allowing small differences between OpenCV builds.

**5. Plan.** `plan_stabilization`: the path solver. Compare with `smooth.py`.

**6. Track.** `track_camera`: SIFT, 2-point rotation RANSAC, spanning tree, bundle adjustment. Hardest, so last.
After this, no Python is needed.

**Later, if jobs ask for it:** static regions other than a top band, automatic cut suggestions, deflicker, WebP, AVIF or
MP4 output, and tools for other kinds of image job.
