"""Run the original zone comparison against the LayeredCloudCapture output."""
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
import json
import runpy
import shutil
import sys
import tempfile


def main():
    project = Path(__file__).resolve().parents[2]
    scripts = project / "Docs/CloudConceptImplementationProbe/scripts"
    captures = project / "Screenshots/LayeredClouds"
    times = ("day", "sunset", "night")
    scratch = (project / "Temp").resolve()
    scratch.mkdir(exist_ok=True)
    original_argv = sys.argv
    result = StringIO()
    with tempfile.TemporaryDirectory(prefix="LayeredCloudZones-", dir=scratch) as folder:
        root = Path(folder)
        (root / "fx").mkdir()
        shutil.copyfile(scripts / "pal.json", root / "pal.json")
        for time in times:
            name = f"{time}_hor"
            shutil.copyfile(captures / f"{name}.png", root / "fx" / f"{name}.png")
            shutil.copyfile(captures / f"{name}_mask.png", root / "fx" / f"{name}_a.png")
        sys.argv = [str(scripts / "zone.py"), "--", str(root), *(
            f"{time}_hor={time.title()}" for time in times)]
        try:
            with redirect_stdout(result):
                runpy.run_path(str(scripts / "zone.py"), run_name="__main__")
        finally:
            sys.argv = original_argv
    json_line = next(line for line in result.getvalue().splitlines() if line.startswith("JSON"))
    data = json.loads(json_line[4:])
    (captures / "zones.json").write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    for name, measurement in data.items():
        print(f"{name}: mean zone dE {measurement['meanDE']:.1f}")


if __name__ == "__main__":
    main()
