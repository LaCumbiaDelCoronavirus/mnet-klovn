"""Convert Space Station 13 DMM maps into Klovnstation 14 v7 map files.

The package is deliberately split along the pipeline:

``dmm``
    TGM DMM parsing into cells and atoms.
``dm``
    DreamMaker source indexing, used for defaults such as names and directions.
``catalog``
    The SS14 prototype catalogue plus candidate search.
``mapping``
    Curated rules, the learned cache and the LLM fallback.
``llm``
    A tiny OpenAI-compatible client for the local ``strata`` server.
``ss14map``
    Compilation into tiles and entities, and serialisation to YAML v7.
``report``
    JSON sidecar and human summary.
"""

from __future__ import annotations

__all__ = ["__version__"]

__version__ = "0.1.0"
