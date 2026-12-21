#!/usr/bin/env python3
"""
Derives the current phase of docs/PLANO_DESENVOLVIMENTO.md from its own checkboxes (owner decision, 2026-11-29:
the phase is "updated dynamically", never typed by hand).

Rule: the current phase is the lowest "## FASE n" whose exit-validation section ("### Validação de Saída ...") still
has an open "- [ ]" item. Every checkbox of each phase is also counted, for the progress table.

The script rewrites only the block between the markers
    <!-- plan-status:begin -->  ...  <!-- plan-status:end -->
in the plan. Run it after ticking or adding plan items:

    python3 -I tools/plan_status.py           # rewrite the block
    python3 -I tools/plan_status.py --check   # exit 1 when the block is out of date (CI, content tests)
"""

import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PLAN = os.path.join(ROOT, "docs", "PLANO_DESENVOLVIMENTO.md")
BEGIN = "<!-- plan-status:begin -->"
END = "<!-- plan-status:end -->"

PHASE_RE = re.compile(r"^## FASE (\d+)")
BOX_RE = re.compile(r"^\s*- \[( |x|X)\]")
EXIT_PREFIX = "### Validação de Saída"


def count(lines):
    """Returns {phase: {"done", "open", "exit_done", "exit_open"}} from the plan lines."""
    phases = {}
    phase = None
    in_exit = False
    for line in lines:
        m = PHASE_RE.match(line)
        if m:
            phase = int(m.group(1))
            phases[phase] = {"done": 0, "open": 0, "exit_done": 0, "exit_open": 0}
            in_exit = False
            continue
        if line.startswith("## "):
            phase = None
            continue
        if phase is None:
            continue
        if line.startswith("### "):
            in_exit = line.startswith(EXIT_PREFIX)
            continue
        b = BOX_RE.match(line)
        if not b:
            continue
        done = b.group(1) in ("x", "X")
        phases[phase]["done" if done else "open"] += 1
        if in_exit:
            phases[phase]["exit_done" if done else "exit_open"] += 1
    return phases


def render(phases):
    current = next((p for p in sorted(phases) if phases[p]["exit_open"] > 0), None)
    if current is None:
        head = "> **Fase atual (calculada): todas as fases com critérios de saída cumpridos — v1 pronta para o aceite final.**"
    else:
        head = (f"> **Fase atual (calculada): Fase {current}** — a fase mais baixa que ainda tem critério de saída em aberto. "
                "Não se escreve à mão: `python3 -I tools/plan_status.py` recalcula este bloco a partir das caixas marcadas "
                "do plano (regra no `AGENTS.md` §4).")
    rows = ["", "| Fase | Itens marcados | Critérios de saída | Situação |", "|---|---|---|---|"]
    for p in sorted(phases):
        c = phases[p]
        total = c["done"] + c["open"]
        exit_total = c["exit_done"] + c["exit_open"]
        if c["exit_open"] == 0 and exit_total > 0:
            state = "concluída"
        elif p == current:
            state = "atual"
        elif current is not None and p > current and c["done"] > 0:
            state = "adiantada em paralelo"
        else:
            state = "aberta"
        rows.append(f"| Fase {p} | {c['done']}/{total} | {c['exit_done']}/{exit_total} | {state} |")
    return "\n".join([head] + rows)


def main():
    check = "--check" in sys.argv[1:]
    with open(PLAN, encoding="utf-8") as f:
        text = f.read()
    if BEGIN not in text or END not in text:
        print(f"plan_status: markers {BEGIN} / {END} not found in {PLAN}", file=sys.stderr)
        return 2
    before, rest = text.split(BEGIN, 1)
    _, after = rest.split(END, 1)
    block = render(count(text.splitlines()))
    updated = f"{before}{BEGIN}\n{block}\n{END}{after}"
    if check:
        if updated != text:
            print("plan_status: the phase block is out of date; run python3 -I tools/plan_status.py", file=sys.stderr)
            return 1
        return 0
    if updated != text:
        with open(PLAN, "w", encoding="utf-8", newline="\n") as f:
            f.write(updated)
    print(block)
    return 0


if __name__ == "__main__":
    sys.exit(main())
