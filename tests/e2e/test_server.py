"""End-to-end check: the built server, driven by the official Python MCP client, on real JPEGs made by Pillow.

  dotnet build && pip install mcp pillow pytest && pytest tests/e2e
"""
import asyncio
from pathlib import Path

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client
from PIL import Image
from PIL.TiffImagePlugin import IFDRational

REPO = Path(__file__).resolve().parents[2]
DLL = REPO / "src/BurstImage.McpServer/bin/Debug/net10.0/burst-image-mcp.dll"


def make_burst(folder, subseconds=("00", "10", "20", "95")):
    for i, sub in enumerate(subseconds, start=8):   # 8..11 checks natural order
        im = Image.linear_gradient("L").resize((640, 427)).convert("RGB")
        exif = Image.Exif()
        exif[0x0112] = 1
        exif.get_ifd(0x8769).update({0x9003: "2026:01:02 03:04:05", 0x9291: sub, 0x829A: IFDRational(1, 250), 0x920A: IFDRational(35), 0x8827: 400})
        im.save(folder / f"IMG{i}.jpg", exif=exif)


async def session(root, *calls):
    params = StdioServerParameters(command="dotnet", args=[str(DLL), "--root", str(root)])
    async with stdio_client(params) as (r, w), ClientSession(r, w) as s:
        await s.initialize()
        tools = await s.list_tools()
        return tools, [await s.call_tool("probe_sequence", c) for c in calls]


def test_probe(tmp_path):
    root = tmp_path / "röot"
    root.mkdir()
    make_burst(root)
    cut = (root / "IMG11.jpg").read_bytes()[:-50]
    tools, (full,) = asyncio.run(session(root, {"folder": str(root)}))
    assert [t.name for t in tools.tools] == ["probe_sequence"]
    d = full.model_dump(by_alias=True)["structuredContent"]
    assert [f["file"] for f in d["frames"]] == ["IMG8.jpg", "IMG9.jpg", "IMG10.jpg", "IMG11.jpg"]
    assert d["ready"] and d["median_gap_seconds"] == 0.1 and d["breaks_before"] == [3]
    j = d["frames"][1]["jpeg"]
    assert (j["width"], j["height"], j["iso"], j["focal_length_mm"]) == (640, 427, 400, 35)
    assert abs(j["exposure_seconds"] - 0.004) < 1e-9 and j["captured_at"].startswith("2026-01-02T03:04:05.1")

    (root / "IMG11.jpg").write_bytes(cut)
    _, (partial, outside) = asyncio.run(session(root, {"folder": str(root)}, {"folder": str(tmp_path)}))
    d = partial.model_dump(by_alias=True)["structuredContent"]
    assert not d["ready"] and d["complete_count"] == 3
    assert outside.model_dump(by_alias=True)["isError"]
