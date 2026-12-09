"""Compare three descriptions of the same tools with Ollama."""

import argparse
import json
from pathlib import Path
from urllib.request import Request, urlopen


def load_json(path):
    return Path(path).read_text(encoding="utf-8-sig")


def configured_tools(tools, descriptions):
    names = {tool["name"] for tool in tools}
    if descriptions is not None and set(descriptions) != names:
        raise ValueError("Each variant must describe exactly the baseline tools.")
    return [
        {
            "type": "function",
            "function": {
                "name": tool["name"],
                "parameters": tool["inputSchema"],
                "description": (
                    tool.get("description", "")
                    if descriptions is None
                    else descriptions[tool["name"]]
                ),
            },
        }
        for tool in tools
    ]


def ollama_select(model, prompt, tools):
    payload = {
        "model": model,
        "messages": [{"role": "user", "content": prompt}],
        "tools": tools,
        "stream": False,
        "options": {"temperature": 0, "seed": 42},
    }
    request = Request(
        "http://localhost:11434/api/chat",
        data=json.dumps(payload).encode(),
        headers={"Content-Type": "application/json"},
    )
    with urlopen(request, timeout=180) as response:
        calls = json.load(response)["message"].get("tool_calls") or []
    return [call["function"]["name"] for call in calls]


def evaluate(cases, tools, descriptions, select, progress=None):
    if not cases:
        raise ValueError("The evaluation must contain at least one case.")
    names = [tool["name"] for tool in tools]
    if not names or len(set(names)) != len(names):
        raise ValueError("The baseline needs unique tool names.")
    for case in cases:
        if case["expected_tool"] not in (None, "niciunul") and case["expected_tool"] not in names:
            raise ValueError(f"Unknown expected tool: {case['expected_tool']}")
    results = {}
    for variant, overrides in descriptions.items():
        if progress is not None:
            progress(f"Testez {variant} pe {len(cases)} întrebări...")
        offered = configured_tools(tools, overrides)
        details = []
        for case in cases:
            actual = select(case["question"], offered)
            expected = case["expected_tool"]
            if expected == "niciunul":
                expected = None
            correct = actual == ([] if expected is None else [expected])
            details.append({**case, "actual_tools": actual, "correct": correct})
        correct_count = sum(row["correct"] for row in details)
        results[variant] = {
            "correct": correct_count,
            "total": len(details),
            "accuracy_percent": 100 * correct_count / len(details),
            "cases": details,
        }
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--cases", required=True, help="JSON array of question/expected_tool cases")
    parser.add_argument("--tools", required=True, help="MCP tools/list JSON response")
    parser.add_argument("--variants", required=True, help="JSON object with C2 and C3 description maps")
    parser.add_argument("--model", default="llama3.2")
    parser.add_argument("--output", required=True)
    args = parser.parse_args()
    cases = json.loads(load_json(args.cases))
    tools = json.loads(load_json(args.tools))
    tools = tools.get("result", tools)["tools"]
    variants = json.loads(load_json(args.variants))
    if set(variants) != {"C2", "C3"} or not all(isinstance(v, dict) for v in variants.values()):
        parser.error("--variants must contain exactly two description maps, C2 and C3")
    variants = {"C1": None, "C2": variants["C2"], "C3": variants["C3"]}
    results = evaluate(
        cases, tools, variants,
        lambda prompt, offered: ollama_select(args.model, prompt, offered),
        progress=lambda message: print(message, flush=True),
    )
    for name, result in results.items():
        print(f"{name}: {result['correct']}/{result['total']} ({result['accuracy_percent']:.2f}%)")
    Path(args.output).write_text(
        json.dumps({"model": args.model, "results": results}, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )


if __name__ == "__main__":
    main()
