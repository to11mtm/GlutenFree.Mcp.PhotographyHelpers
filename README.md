# GlutenFree.Mcp.PhotographyHelpers

A local .NET MCP server for image-sequence jobs, starting with one: turn a burst of photos into a stabilized
animated PNG or GIF. Photos stay on the PC, because the server runs there and talks to Claude over stdio.

## Status

| Part | State |
|---|---|
| `probe_sequence` tool (.NET) | Works. Tested on generated files only. |
| MCP protocol layer (.NET) | Works with the official Python MCP client. It is a small temporary implementation; see below. |
| Tracking, smoothing, rendering | Python reference scripts in `reference/python`, tested on a synthetic burst. No .NET version yet. |
| Contact sheet, encoding, verification as MCP tools | Planned |
| Windows | Not tested. Everything so far was built and run on Linux with .NET SDK 10.0.116. |

The server does not use the official `ModelContextProtocol` package yet, because NuGet was not reachable where this
repo was created. For the same reason the tests are a plain console program. Replacing both is milestone 1 in
[docs/roadmap.md](docs/roadmap.md).

## Build and test

Needs the .NET 10 SDK. There are no NuGet packages to restore.

```
dotnet build
dotnet run --project tests/BurstImage.Tests
```

End-to-end test with the official Python client: `pip install mcp pillow pytest`, then `pytest tests/e2e`.

## Use it from Claude Code

```
dotnet publish src/BurstImage.McpServer -c Release -o <install folder>
claude mcp add burst-image -- <install folder>/burst-image-mcp --root <photo folder>
```

Repeat `--root` for more folders. The server refuses every path outside them, and it does not start without one.

## Names

The repo is `GlutenFree.Mcp.PhotographyHelpers`. The starter code still uses its working names: `BurstImage.*` for the
projects and namespaces, and `burst-image-mcp` for the server program. Renaming them is an open decision.

## Licence

Apache 2.0, see [LICENSE](LICENSE). gifski is AGPL-3.0 or commercial, so it must stay a separately installed program:
see "Dependencies" in [docs/design.md](docs/design.md).

## Open decisions

Paste the prompt in [docs/interview-prompt.md](docs/interview-prompt.md) into a Claude Code session here to work
through them.

## Documents

- [docs/design.md](docs/design.md): architecture, tools, dependencies
- [docs/interview-prompt.md](docs/interview-prompt.md): prompt for settling the open decisions
- [docs/roadmap.md](docs/roadmap.md): milestones
- [docs/knowledge-capture.md](docs/knowledge-capture.md): how image sessions feed what they learn into this project
- [reference/python/README.md](reference/python/README.md): the working scripts
