"""Command line interface: ``python -m dmm2yaml <map.dmm>``."""

from __future__ import annotations

import argparse
import logging
import sys
import time
from pathlib import Path

from .catalog import load_catalog
from .dm import DmIndex
from .dmm import DmmParseError, parse_dmm
from .llm import DEFAULT_ENDPOINT, DEFAULT_MODEL, LlmClient
from .mapping import LearnedCache, MappingResolver, RuleSet
from .report import RenderedLevel, build_report, write_report
from .ss14map import DEFAULT_ENGINE_VERSION, MapSettings, compile_map, render_level, stack_id_for

LOG = logging.getLogger("dmm2yaml")

PROJECT_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_RULES = PROJECT_ROOT / "data" / "mappings.yml"
DEFAULT_LEARNED = PROJECT_ROOT / "data" / "mappings.learned.yml"
DEFAULT_CACHE = PROJECT_ROOT / ".cache"


def _looks_like_repo(path: Path) -> bool:
    return (path / "Resources" / "Prototypes").is_dir() and (path / "Content.Shared").is_dir()


def default_repo_root() -> Path:
    """Find the Klovnstation 14 checkout this tool lives in."""
    here = Path(__file__).resolve()
    for parent in here.parents:
        if _looks_like_repo(parent):
            return parent
    for parent in Path.cwd().resolve().parents:
        if _looks_like_repo(parent):
            return parent
    return PROJECT_ROOT.parents[2]


def _progress(label: str, *, quiet: bool):
    if quiet:
        return None
    last = 0.0

    def report(*args) -> None:
        nonlocal last
        now = time.monotonic()
        if now - last < 0.2 and args[0] != args[1]:
            return
        last = now
        if len(args) >= 3 and isinstance(args[2], str):
            detail = f" ({args[2]})"
            done, total = args[0], args[1]
        else:
            detail = ""
            done, total = args[0], args[1]
        print(f"\r{label}: {done}/{total}{detail}", end="", file=sys.stderr, flush=True)
        if done >= total:
            print(file=sys.stderr, flush=True)

    return report


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="dmm2yaml",
        description=(
            "Convert a Space Station 13 /tg/station DMM map into Klovnstation 14 "
            "v7 YAML map files, using real prototype ids from the repository."
        ),
    )
    parser.add_argument("input", type=Path, help="input .dmm file")
    parser.add_argument(
        "-o",
        "--output-dir",
        type=Path,
        default=None,
        help="directory for generated maps (default: next to the input)",
    )
    parser.add_argument("--name", default=None, help="map name (default: input file stem)")
    parser.add_argument(
        "--repo-root",
        type=Path,
        default=None,
        help="Klovnstation 14 checkout to read prototypes from (default: auto-detect)",
    )
    parser.add_argument(
        "--dm-root",
        type=Path,
        default=None,
        help="tgstation code/ directory, used for names, descriptions and directions",
    )
    parser.add_argument("--rules", type=Path, default=DEFAULT_RULES, help="curated mapping rules")
    parser.add_argument(
        "--learned",
        type=Path,
        default=DEFAULT_LEARNED,
        help="persistent learned mapping cache",
    )
    parser.add_argument(
        "--learn",
        action=argparse.BooleanOptionalAction,
        default=True,
        help="save LLM answers to the learned cache (default: yes)",
    )
    parser.add_argument(
        "--relearn",
        action="store_true",
        help="ignore learned answers and ask the LLM again",
    )
    parser.add_argument(
        "--no-llm",
        action="store_true",
        help="never call the LLM; unmapped paths are reported and dropped",
    )
    parser.add_argument("--endpoint", default=DEFAULT_ENDPOINT, help="OpenAI-compatible base URL")
    parser.add_argument("--model", default=DEFAULT_MODEL, help="model name")
    parser.add_argument("--api-key", default=None, help="bearer token, when the server wants one")
    parser.add_argument("--llm-timeout", type=float, default=180.0, help="request timeout, seconds")
    parser.add_argument("--llm-retries", type=int, default=2, help="retries per failed request")
    parser.add_argument(
        "--thinking",
        action=argparse.BooleanOptionalAction,
        default=False,
        help="let the model think before answering (default: no)",
    )
    parser.add_argument(
        "--max-candidates", type=int, default=20, help="candidate prototypes per question"
    )
    parser.add_argument("--batch-size", type=int, default=16, help="questions per LLM request")
    parser.add_argument(
        "--rebuild-catalog",
        action="store_true",
        help="ignore the cached prototype catalogue and rebuild it",
    )
    parser.add_argument(
        "--z",
        type=int,
        action="append",
        default=None,
        help="only convert this z-level (repeatable)",
    )
    parser.add_argument(
        "--no-z-stack",
        action="store_true",
        help="do not link multi-z levels with KsAutoZLevel",
    )
    parser.add_argument(
        "--stack-id", default=None, help="KsAutoZLevel id shared by every level (default: map name)"
    )
    parser.add_argument(
        "--station",
        default=None,
        help="optional BecomesStation id; omit for maps that have no station config",
    )
    parser.add_argument(
        "--engine-version", default=DEFAULT_ENGINE_VERSION, help="value for meta.engineVersion"
    )
    parser.add_argument(
        "--report", type=Path, default=None, help="report path (default: <stem>.report.json)"
    )
    parser.add_argument(
        "--dry-run", action="store_true", help="plan and report, but do not write map files"
    )
    parser.add_argument("-q", "--quiet", action="store_true", help="suppress progress output")
    parser.add_argument("-v", "--verbose", action="store_true", help="debug logging")
    return parser


def _select_levels(dmm, wanted: list[int] | None):
    available = sorted({z for (_, _, z) in dmm.cells}) or [1]
    if wanted is None:
        return available
    missing = [z for z in wanted if z not in available]
    if missing:
        raise SystemExit(
            f"z-level(s) {', '.join(map(str, missing))} not in map; available: "
            f"{', '.join(map(str, available))}"
        )
    return sorted(set(wanted))


def _output_paths(
    input_path: Path,
    output_dir: Path,
    stem: str,
    levels: list[int],
    *,
    forced_z: bool,
) -> dict[int, Path]:
    paths: dict[int, Path] = {}
    multiple = len(levels) > 1 or forced_z
    for z in levels:
        suffix = f"-z{z}" if multiple else ""
        paths[z] = output_dir / f"{stem}{suffix}.yml"
    return paths


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    logging.basicConfig(
        level=logging.DEBUG if args.verbose else logging.WARNING,
        format="%(levelname)s %(name)s: %(message)s",
    )

    started = time.monotonic()
    input_path: Path = args.input
    if not input_path.is_file():
        parser.error(f"input map not found: {input_path}")

    repo_root = (args.repo_root or default_repo_root()).resolve()
    try:
        dmm = parse_dmm(input_path)
    except (DmmParseError, OSError) as error:
        print(f"error: {error}", file=sys.stderr)
        return 2
    if not args.quiet:
        stats = dmm.stats()
        print(
            f"read {input_path.name}: {dmm.width}x{dmm.height}x{dmm.depth}, "
            f"{stats['cells']} cells, {stats['atoms']} atoms",
            file=sys.stderr,
        )

    try:
        catalog = load_catalog(
            repo_root,
            cache_dir=DEFAULT_CACHE,
            refresh=args.rebuild_catalog,
            progress=_progress("catalog", quiet=args.quiet),
        )
    except FileNotFoundError as error:
        print(f"error: {error}", file=sys.stderr)
        return 2
    for warning in catalog.warnings[:5]:
        LOG.warning("catalog: %s", warning)

    dm_index = DmIndex()
    if args.dm_root is not None:
        if not args.dm_root.exists():
            print(f"error: --dm-root not found: {args.dm_root}", file=sys.stderr)
            return 2
        dm_index.load_tree(args.dm_root, progress=_progress("dm sources", quiet=args.quiet))
    elif not args.quiet:
        print("no --dm-root: using DMM variables only", file=sys.stderr)

    rules = RuleSet.load(args.rules)
    learned = LearnedCache(args.learned if args.learn else None, enabled=args.learn)

    llm: LlmClient | None = None
    if not args.no_llm:
        llm = LlmClient(
            args.endpoint,
            args.model,
            api_key=args.api_key,
            timeout=args.llm_timeout,
            retries=args.llm_retries,
            enable_thinking=args.thinking,
        )
        if not llm.health():
            LOG.warning("LLM at %s is not reachable; continuing without it", args.endpoint)
            llm = None

    resolver = MappingResolver(
        catalog,
        dm_index,
        rules,
        learned=learned,
        llm=llm,
        relearn=args.relearn,
        candidate_limit=args.max_candidates,
        batch_size=args.batch_size,
        on_progress=_progress("llm", quiet=args.quiet),
    )

    plan = resolver.plan_map(dmm)
    if not args.quiet:
        print(
            f"planned {len(plan.turfs)} turf(s) and {len(plan.objects)} object type(s); "
            f"{len(plan.unknown)} unmapped",
            file=sys.stderr,
        )

    compiled = compile_map(dmm, resolver, on_progress=_progress("compile", quiet=args.quiet))

    levels = _select_levels(dmm, args.z)
    forced_z = args.z is not None
    name = args.name or dmm.name
    stem = input_path.stem
    output_dir = args.output_dir or input_path.parent
    paths = _output_paths(input_path, output_dir, stem, levels, forced_z=forced_z)

    stack_id = None
    if len(levels) > 1 and not args.no_z_stack:
        stack_id = args.stack_id or stack_id_for(name)

    settings = MapSettings(
        name=name,
        engine_version=args.engine_version,
        station_id=args.station,
        z_stack_id=stack_id,
        lowest_z=min(levels),
    )

    rendered_levels: list[RenderedLevel] = []
    for z in levels:
        level = compiled.level_for(z)
        if level is None:
            continue
        rendered = render_level(level, settings)
        rendered_levels.append(
            RenderedLevel(z=z, path=str(paths[z]), rendered=rendered, tiles=level.tile_count)
        )
        if not args.dry_run:
            paths[z].parent.mkdir(parents=True, exist_ok=True)
            paths[z].write_text(rendered.text, encoding="utf-8")
            if not args.quiet:
                print(f"wrote {paths[z]}", file=sys.stderr)

    if learned.save() and not args.quiet:
        print(f"updated {args.learned}", file=sys.stderr)

    warnings = list(dmm.warnings) + list(catalog.warnings) + list(compiled.warnings)
    report = build_report(
        dmm=dmm,
        plan=plan,
        compiled=compiled,
        levels=rendered_levels,
        catalog=catalog,
        input_path=str(input_path),
        elapsed_seconds=time.monotonic() - started,
        warnings=warnings,
        map_name=name,
    )
    report_path = args.report or (output_dir / f"{stem}.report.json")
    write_report(report_path, report)

    print(report.summary())
    print(f"report: {report_path}", file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
