# Python reference scripts

These are the scripts that work today. The .NET tools should reproduce their results. They are cleaned-up copies of
the ones used in chat sessions: same method, but with arguments instead of fixed paths, and checks against overwriting.

```
pip install -r requirements.txt
python prep.py   <photo folder> <job folder>
python track.py  <job folder> --static-top 0.42
python smooth.py <job folder> [--cuts 5 6] [--loop] [--keep 0.90]
python rend.py   <photo folder> <job folder> <output folder> --short-side 1080
```

1. **prep** makes working copies (short side 1168 px), a contact sheet and `meta.json`. Look at the sheet to choose the
   static part of the picture and the cuts.
2. **track** estimates rotation and focal scale per frame. `--static-top` is the fraction of the height, from the top,
   that shows only background. It stops if a frame cannot be linked to the others.
3. **smooth** plans the camera path. A cut number is the first frame of a new shot.
4. **rend** warps each original once and counts edge-gap pixels, which should be 0.

Then encode with separate programs:

```
ffmpeg -framerate 10 -i <output folder>/%04d.png -plays 0 -pred mixed -compression_level 6 -f apng out.png
gifski --fps 10 -W 720 -H 1080 -Q 100 -o out.gif <output folder>/*.png
```

Test with `pip install pytest`, then `pytest`. It generates its own pictures with a known camera path.

Limits: the static region must be a band at the top; the sensor is assumed full frame unless `--sensor-long-mm` is
given; the camera is assumed to rotate, not move sideways; and real magenta pixels (255, 0, 255) count as edge gaps.
