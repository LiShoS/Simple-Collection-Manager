"""Run SCM checks in a fresh source tree. Native Windows smoke tests live in Build.ps1."""

import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import os
from pathlib import Path
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
WEB = ROOT / "src/Scm.Desktop/Web"
PYTHON = sys.executable


def run(label, *command, env=None, verbose=False, timeout=None):
    # Browser subprocesses can inherit handles. Wait for the test process itself,
    # even when a failed browser fixture has left a child process holding stdout.
    with tempfile.TemporaryFile() as log:
        try:
            result = subprocess.run(command, cwd=ROOT, env=env, stdout=log,
                                    stderr=subprocess.STDOUT, timeout=timeout)
        except subprocess.TimeoutExpired as error:
            log.seek(0)
            output = log.read().decode("utf-8", errors="replace")
            raise SystemExit(f"FAILED {label} (timed out after {timeout} seconds)\n{output}") from error
        log.seek(0)
        output = log.read().decode("utf-8", errors="replace")
    if result.returncode:
        raise SystemExit(f"FAILED {label} (exit {result.returncode})\n{output}")
    lines = output.splitlines()
    checks = sum(line.startswith("PASS:") for line in lines)
    if lines and lines[0].endswith(" checks passed"):
        checks = int(lines[0].split()[0])
    if verbose:
        print(output.strip(), flush=True)
    suffix = f" ({checks} checks)" if checks else ""
    print(f"OK {label}{suffix}", flush=True)
    return checks


def browser_checks(temp, jobs):
    from playwright.sync_api import sync_playwright

    if not os.environ.get("CHROMIUM"):
        with sync_playwright() as pw:
            os.environ["CHROMIUM"] = pw.chromium.executable_path
    screenshots = Path(os.environ.get("SCM_SCREENSHOTS", temp)).resolve()

    def suite(script):
        out = screenshots / script.stem
        out.mkdir(exist_ok=True, parents=True)
        return run(script.name, PYTHON, script, env=dict(os.environ, SCM_SCREENSHOTS=str(out)), timeout=300)

    scripts = sorted(p for p in HERE.glob("*_test.py") if p.name != "backend_sql_test.py")
    # Start the longest suite first. Each worker has its own browser and fixture.
    scripts.sort(key=lambda p: p.stat().st_size, reverse=True)
    failures = []
    count = 0
    with ThreadPoolExecutor(max_workers=jobs) as pool:
        running = {pool.submit(suite, script): script for script in scripts}
        for task in as_completed(running):
            try:
                count += task.result()
            except SystemExit as error:
                print(error, file=sys.stderr, flush=True)
                failures.append(running[task].name)
    if failures:
        raise SystemExit("Failed suites: " + ", ".join(sorted(failures)))
    print(f"{count} browser checks across {len(scripts)} suites", flush=True)
    suite(HERE / "editor_integration.py")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--publish", action="store_true", help="publish a temporary Windows x64 EXE and verify it")
    parser.add_argument("--jobs", type=int, default=3, help="parallel browser suites (default 3)")
    args = parser.parse_args()
    if args.jobs < 1:
        parser.error("--jobs must be positive")
    if os.getenv("PYTHONOPTIMIZE") or not __debug__:
        parser.error("Python assertions must be enabled")
    os.environ.update(PYTHONUTF8="1", PYTHONDONTWRITEBYTECODE="1")
    run("Release build", "dotnet", "build", "SimpleCollectionManager.sln", "-m:1", "-c", "Release", verbose=True)
    run("Core", "dotnet", ROOT / "tests/Scm.Tests/bin/Release/net10.0/Scm.Tests.dll")
    run("Source and contracts", PYTHON, HERE / "validate_source.py")
    run("SQLite", PYTHON, HERE / "backend_sql_test.py")
    run("Branding", PYTHON, HERE / "validate_icons.py")
    for script in sorted(WEB.glob("*.js")):
        run(script.name, "node", "--check", script)
    run("Frontend", "node", HERE / "frontend_regressions.cjs")
    run("Scale", "dotnet", HERE / "Scale/bin/Release/net10.0/Scale.dll", verbose=True)
    run("Catalogue benchmark", "node", HERE / "catalogue-benchmark.cjs", verbose=True)
    with tempfile.TemporaryDirectory(prefix="SCM-check-") as temp:
        if args.publish:
            stage = Path(temp) / "publish"
            run("Single-file publish", "dotnet", "publish", ROOT / "src/Scm.Desktop/Scm.Desktop.csproj",
                "-m:1", "-c", "Release", "-r", "win-x64", "--self-contained", "true",
                "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
                "-p:DebugType=None", "-p:DebugSymbols=false", "-o", stage, verbose=True)
            run("Published EXE and icons", PYTHON, HERE / "validate_published.py", stage)
        browser_checks(temp, args.jobs)
    print("All requested checks passed. Run Build.cmd on Windows for native WPF and WebView2 checks.")


if __name__ == "__main__":
    main()
