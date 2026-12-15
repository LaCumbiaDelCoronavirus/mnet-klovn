"""Minimal OpenAI-compatible client for the local ``strata`` server.

The client only does what this tool needs: ask a batch of mapping questions and
get a batch of JSON answers back.  It is deliberately built on the standard
library so the tool runs anywhere Python does, with no extra packages.
"""

from __future__ import annotations

import json
import logging
import time
import urllib.error
import urllib.request
from typing import Any

_LOG = logging.getLogger(__name__)

DEFAULT_ENDPOINT = "http://127.0.0.1:8080"
DEFAULT_MODEL = "qwen3.8-flash-next-iq3_s"

_SYSTEM_PROMPT = (
    "You convert Space Station 13 (BYOND DreamMaker) maps to Space Station 14. "
    "You receive SS13 type paths with their in-game name, description and icon state, "
    "plus a shortlist of real SS14 prototype ids that may correspond to them. "
    "Pick the single best prototype from the candidate list. "
    "Never invent a prototype id: answer null when no candidate fits. "
    "Answer with JSON only, no prose and no code fences."
)

_USER_TEMPLATE = (
    "Map every item below. For each item answer with its integer id and one of:\n"
    '- {"id": <id>, "proto": "<candidate id>"} when a candidate is a good match,\n'
    '- {"id": <id>, "proto": null, "reason": "<why nothing fits>"} otherwise.\n'
    'Optionally include "confidence" (0..1) and a one-sentence "reason".\n'
    "Return exactly one JSON object, shaped like "
    '{"answers": [{"id": 0, "proto": "AirAlarm", "confidence": 0.9}]}.\n\n'
    "Items:\n{items}"
)


class LlmError(RuntimeError):
    """The LLM could not produce a usable answer."""


def _extract_json(text: str) -> dict[str, Any]:
    """Best-effort extraction of a JSON object from a model answer."""
    text = text.strip()
    if text.startswith("```"):
        # ```json ... ``` or ``` ... ```
        lines = text.splitlines()
        if lines:
            lines = lines[1:]
        if lines and lines[-1].strip().startswith("```"):
            lines = lines[:-1]
        text = "\n".join(lines).strip()
    try:
        parsed = json.loads(text)
        if isinstance(parsed, dict):
            return parsed
        if isinstance(parsed, list):
            return {"answers": parsed}
    except json.JSONDecodeError:
        pass
    start = text.find("{")
    end = text.rfind("}")
    if start >= 0 and end > start:
        try:
            parsed = json.loads(text[start : end + 1])
            if isinstance(parsed, dict):
                return parsed
        except json.JSONDecodeError:
            pass
    raise LlmError(f"model did not return JSON: {text[:400]!r}")


def _normalise_answer(raw: Any) -> dict[str, Any] | None:
    if not isinstance(raw, dict):
        return None
    answer: dict[str, Any] = {}
    for key in ("proto", "tile", "entity"):
        value = raw.get(key)
        if value is None or (isinstance(value, str) and value.strip().lower() in ("", "null", "none")):
            continue
        if isinstance(value, str):
            answer[key] = value.strip()
    if raw.get("drop") is True:
        answer["drop"] = True
    confidence = raw.get("confidence")
    if isinstance(confidence, (int, float)) and not isinstance(confidence, bool):
        answer["confidence"] = max(0.0, min(1.0, float(confidence)))
    reason = raw.get("reason")
    if isinstance(reason, str) and reason.strip():
        answer["reason"] = reason.strip()[:300]
    return answer or None


class LlmClient:
    """Batch mapper backed by an OpenAI-compatible ``/v1/chat/completions`` API."""

    def __init__(
        self,
        endpoint: str = DEFAULT_ENDPOINT,
        model: str = DEFAULT_MODEL,
        *,
        api_key: str | None = None,
        timeout: float = 180.0,
        retries: int = 2,
        enable_thinking: bool = False,
        temperature: float = 0.0,
        max_tokens: int = 4096,
    ):
        endpoint = endpoint.rstrip("/")
        if endpoint.endswith("/v1"):
            endpoint = endpoint[: -len("/v1")]
        self.endpoint = endpoint
        self.model = model
        self.api_key = api_key
        self.timeout = timeout
        self.retries = max(0, retries)
        self.enable_thinking = enable_thinking
        self.temperature = temperature
        self.max_tokens = max_tokens
        self.requests = 0
        self.prompt_tokens = 0
        self.completion_tokens = 0

    # ------------------------------------------------------------------
    # Transport
    # ------------------------------------------------------------------

    def _url(self, path: str) -> str:
        return f"{self.endpoint}/v1/{path.lstrip('/')}"

    def _headers(self) -> dict[str, str]:
        headers = {"Content-Type": "application/json"}
        if self.api_key:
            headers["Authorization"] = f"Bearer {self.api_key}"
        return headers

    def _post(self, path: str, payload: dict[str, Any]) -> dict[str, Any]:
        body = json.dumps(payload).encode("utf-8")
        request = urllib.request.Request(
            self._url(path), data=body, headers=self._headers(), method="POST"
        )
        last_error: Exception | None = None
        for attempt in range(self.retries + 1):
            try:
                with urllib.request.urlopen(request, timeout=self.timeout) as response:
                    data = json.loads(response.read().decode("utf-8"))
                if not isinstance(data, dict):
                    raise LlmError("response is not a JSON object")
                return data
            except urllib.error.HTTPError as error:
                detail = ""
                try:
                    detail = error.read().decode("utf-8", "replace")[:400]
                except OSError:
                    pass
                last_error = LlmError(f"HTTP {error.code}: {detail}")
            except (urllib.error.URLError, TimeoutError, OSError) as error:
                last_error = LlmError(f"request failed: {error}")
            except json.JSONDecodeError as error:
                last_error = LlmError(f"invalid JSON response: {error}")
            if attempt < self.retries:
                delay = min(8.0, 0.5 * (2**attempt))
                _LOG.warning("LLM request failed (%s), retrying in %.1fs", last_error, delay)
                time.sleep(delay)
        raise last_error or LlmError("request failed")

    def health(self) -> bool:
        """Cheap reachability probe against the models endpoint."""
        request = urllib.request.Request(self._url("models"), headers=self._headers())
        try:
            with urllib.request.urlopen(request, timeout=min(self.timeout, 10.0)) as response:
                return response.status == 200
        except (urllib.error.URLError, TimeoutError, OSError):
            return False

    # ------------------------------------------------------------------
    # Mapping
    # ------------------------------------------------------------------

    @staticmethod
    def _render_items(questions: list[dict[str, Any]]) -> str:
        items: list[dict[str, Any]] = []
        for index, question in enumerate(questions):
            item: dict[str, Any] = {
                "id": index,
                "typepath": question.get("typepath", ""),
                "name": question.get("name", ""),
                "candidates": question.get("candidates", []),
            }
            description = question.get("description")
            if description:
                item["description"] = str(description)[:300]
            icon_state = question.get("icon_state")
            if icon_state:
                item["icon_state"] = icon_state
            variables = question.get("variables")
            if variables:
                item["variables"] = variables
            items.append(item)
        return json.dumps(items, ensure_ascii=False)

    def map_objects(
        self, questions: list[dict[str, Any]]
    ) -> tuple[dict[str, dict[str, Any]], dict[str, int]]:
        """Ask the model to pick a prototype for each question.

        Questions are dicts with ``typepath``, ``name``, optional ``description``,
        ``icon_state``, ``variables`` and a list of candidate prototype ids.
        Answers are keyed by the question's type path.
        """
        if not questions:
            return {}, {}
        prompt = _USER_TEMPLATE.format(items=self._render_items(questions))
        payload: dict[str, Any] = {
            "model": self.model,
            "temperature": self.temperature,
            "max_tokens": self.max_tokens,
            "messages": [
                {"role": "system", "content": _SYSTEM_PROMPT},
                {"role": "user", "content": prompt},
            ],
        }
        if not self.enable_thinking:
            payload["chat_template_kwargs"] = {"enable_thinking": False}

        self.requests += 1
        response = self._post("chat/completions", payload)
        usage = response.get("usage") or {}
        prompt_tokens = int(usage.get("prompt_tokens", 0) or 0)
        completion_tokens = int(usage.get("completion_tokens", 0) or 0)
        self.prompt_tokens += prompt_tokens
        self.completion_tokens += completion_tokens

        choices = response.get("choices") or []
        if not choices or not isinstance(choices, list):
            raise LlmError("response has no choices")
        message = choices[0].get("message") if isinstance(choices[0], dict) else None
        content = message.get("content") if isinstance(message, dict) else None
        if not isinstance(content, str) or not content.strip():
            raise LlmError("response has no message content")
        parsed = _extract_json(content)
        raw_answers = parsed.get("answers", parsed)

        answers: dict[str, dict[str, Any]] = {}
        if isinstance(raw_answers, list):
            for raw in raw_answers:
                if not isinstance(raw, dict):
                    continue
                try:
                    index = int(raw.get("id"))
                except (TypeError, ValueError):
                    continue
                answer = _normalise_answer(raw)
                if answer is None or index < 0 or index >= len(questions):
                    continue
                answers[questions[index]["typepath"]] = answer
        elif isinstance(raw_answers, dict):
            # Also accept {"<typepath>": {...}} or {"<id>": {...}}.
            for key, raw in raw_answers.items():
                answer = _normalise_answer(raw if isinstance(raw, dict) else {"proto": raw})
                if answer is None:
                    continue
                if key in {question["typepath"] for question in questions}:
                    answers[str(key)] = answer
                else:
                    try:
                        index = int(key)
                    except (TypeError, ValueError):
                        continue
                    if 0 <= index < len(questions):
                        answers[questions[index]["typepath"]] = answer
        else:
            raise LlmError("answers are neither a list nor a mapping")

        return answers, {"prompt_tokens": prompt_tokens, "completion_tokens": completion_tokens}
