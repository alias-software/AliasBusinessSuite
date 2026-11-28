"""Semgrep registry-pack gate with rule inventory (approved exception EX-02, docs/REVIEW-GATES.md section 5).

Runs INSIDE the pinned Semgrep container (called by scripts/ci.sh and scripts/ci.ps1), repository at /src (read-only).
stdout: JSON rule inventory (redirected by the caller to artifacts/semgrep-rules.json). stderr: scan log + summary.

1. Runs the scan exactly as before: `semgrep scan --strict --error --config p/...` (Semgrep's own registry
   resolution, so registry-origin trust rules are unchanged), plus `--time --json-output` to obtain the IDs of the
   rules Semgrep executed (rules for languages without target files are loaded but not executed).
2. Downloads the same pack URLs Semgrep uses (https://semgrep.dev/c/<pack>) to hash every rule body
   (SHA-256 of canonical JSON) and each pack; this is the loaded rule set. Any download or parse failure, an empty
   pack, or an executed rule that is not in the hashed set fails the gate.
3. Compares with the committed baseline (.semgrep/registry-baseline.txt: "<rule-id> <sha256>" per line):
   a baseline rule that is no longer in the packs FAILS the gate (removed rules need review + a baseline update in a PR);
   new rules and modified rule bodies are reported, not failing.

Usage: python3 semgrep-registry.py --baseline FILE [--print-baseline] PACK...
  --print-baseline: print a fresh baseline for the current registry content to stdout and exit (no scan).
"""
import datetime
import hashlib
import json
import subprocess
import sys

import requests

REGISTRY = "https://semgrep.dev/c/"
COUNT_NOTE = ("Semgrep's 'Ran N rules' line is its CLI scan-plan estimate (planned rules minus rules it predicts "
              "unused from per-language target counts and paths filters, scan_report.py); 'executed' is the engine's "
              "--time list of rules actually run, so the two can differ by a few rules.")


def log(message=""):
    print(message, file=sys.stderr, flush=True)


def canonical_sha256(value):
    text = json.dumps(value, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def download_pack(pack):
    url = REGISTRY + pack
    response = requests.get(url, headers={"Accept": "application/json"}, timeout=120)
    response.raise_for_status()
    body = response.json()
    config = body if "rules" in body else body["rule_config"]  # same handling as Semgrep's config_resolver
    if isinstance(config, str):
        config = json.loads(config)
    rules = config["rules"]
    if not rules:
        raise ValueError(f"pack {pack} returned no rules")
    return url, rules


def read_baseline(path):
    baseline = {}
    with open(path, encoding="utf-8") as handle:
        for line in handle:
            line = line.strip()
            if not line or line.startswith("#"):
                continue
            parts = line.split()
            baseline[parts[0]] = parts[1] if len(parts) > 1 else ""
    return baseline


def main(argv):
    args = list(argv)
    print_baseline = "--print-baseline" in args
    if print_baseline:
        args.remove("--print-baseline")
    baseline_path = None
    if "--baseline" in args:
        index = args.index("--baseline")
        baseline_path = args[index + 1]
        del args[index:index + 2]
    packs = args
    if not packs or (baseline_path is None and not print_baseline):
        log("usage: semgrep-registry.py --baseline FILE [--print-baseline] PACK...")
        return 2

    report = {
        "scanDateUtc": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "packs": [],
        "errors": [],
    }

    # Rule bodies and hashes from the registry.
    hashes = {}
    for pack in packs:
        try:
            url, rules = download_pack(pack)
        except Exception as error:  # noqa: BLE001 - any failure must fail the gate
            report["errors"].append(f"download/parse failed for {pack}: {error}")
            continue
        for rule in rules:
            hashes.setdefault(rule["id"], canonical_sha256(rule))
        report["packs"].append({
            "pack": pack,
            "url": url,
            "ruleCount": len(rules),
            "configSha256": canonical_sha256(sorted(rules, key=lambda r: r["id"])),
        })

    if print_baseline:
        if report["errors"]:
            log("\n".join(report["errors"]))
            return 1
        print("# Semgrep registry baseline (EX-02): <rule-id> <sha256 of canonical rule JSON>.")
        print(f"# Packs: {' '.join(packs)}. Generated {report['scanDateUtc']} with scripts/semgrep-registry.py --print-baseline.")
        for rule_id in sorted(hashes):
            print(f"{rule_id} {hashes[rule_id]}")
        return 0

    # The scan itself (unchanged behaviour), with the executed rule IDs captured from --time.
    # --disable-nosem (review N-01): nosemgrep comments cannot silence registry rules either.
    command = ["semgrep", "scan", "--metrics=off", "--disable-version-check", "--strict", "--error", "--disable-nosem",
               "--time", "--json-output=/tmp/semgrep-scan.json"]
    for pack in packs:
        command += ["--config", pack]
    command.append(".")
    scan_exit = subprocess.run(command, cwd="/src", stdout=sys.stderr, check=False).returncode
    report["scanExitCode"] = scan_exit

    executed = []
    try:
        with open("/tmp/semgrep-scan.json", encoding="utf-8") as handle:
            scan = json.load(handle)
        report["semgrepVersion"] = scan.get("version")
        executed = sorted({rule if isinstance(rule, str) else rule.get("id") for rule in scan.get("time", {}).get("rules", [])})
    except Exception as error:  # noqa: BLE001
        report["errors"].append(f"could not read the executed rule list: {error}")
    if not executed:
        report["errors"].append("Semgrep reported no executed rules")
    if not hashes:
        report["errors"].append("no registry rules were loaded")

    # Loaded rule set = everything the packs resolve to (hashed above). Semgrep's --time list contains only the
    # rules it executed (rules for languages without target files are not run), so it must be a subset.
    registry_ids = sorted(hashes)
    report["loadedRuleCount"] = len(registry_ids)
    report["loadedRuleIdsSha256"] = hashlib.sha256("\n".join(registry_ids).encode("utf-8")).hexdigest()
    report["rules"] = [{"id": rule_id, "sha256": hashes[rule_id]} for rule_id in registry_ids]
    report["executedRuleCount"] = len(executed)
    report["executedRuleIds"] = executed
    report["executedRuleCountNote"] = COUNT_NOTE
    report["executedButNotHashed"] = [rule_id for rule_id in executed if rule_id not in hashes]

    baseline = read_baseline(baseline_path)
    report["baseline"] = {
        "file": baseline_path,
        "count": len(baseline),
        "missing": sorted(rule_id for rule_id in baseline if rule_id not in hashes),
        "new": sorted(rule_id for rule_id in registry_ids if rule_id not in baseline),
        "modified": sorted(rule_id for rule_id in registry_ids
                           if rule_id in baseline and baseline[rule_id] and hashes[rule_id] != baseline[rule_id]),
    }
    print(json.dumps(report, indent=2))

    b = report["baseline"]
    log("-- registry rule inventory (EX-02)")
    for pack in report["packs"]:
        log(f"   {pack['pack']}: {pack['ruleCount']} rules, config sha256 {pack['configSha256'][:16]}")
    log(f"   loaded rules: {len(registry_ids)} unique (sorted-ID sha256 {report['loadedRuleIdsSha256'][:16]}); "
        f"executed on this tree: {len(executed)}; baseline {b['count']}; "
        f"missing {len(b['missing'])}, new {len(b['new'])}, modified {len(b['modified'])}")
    log(f"   note: {COUNT_NOTE}")
    for label in ("missing", "new", "modified"):
        for rule_id in b[label]:
            log(f"   {label}: {rule_id}")
    for rule_id in report["executedButNotHashed"]:
        log(f"   executed but not in the hashed pack content (registry changed between requests?): {rule_id}")
    for error in report["errors"]:
        log(f"   ERROR: {error}")

    if scan_exit != 0:
        return scan_exit
    if report["errors"] or b["missing"] or report["executedButNotHashed"]:
        if b["missing"]:
            log("FAIL: baseline rules are no longer in the registry packs - review the removal and update .semgrep/registry-baseline.txt in a PR")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
