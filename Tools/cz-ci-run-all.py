#!/usr/bin/env python3
"""S004 unified CI orchestrator for Co-op Zombies Bucket A verification (offline) + optional Unity EditMode gate."""
import argparse
import datetime
import json
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
CSPROJ = ROOT / 'Tools/CzDomainVerify/CzDomainVerify.csproj'
LOCKFILE = ROOT / 'Temp/UnityLockfile'

DOTNET_SUMMARY_RE = re.compile(
    r'Failed:\s*(\d+),\s*Passed:\s*(\d+),\s*Skipped:\s*(\d+),\s*Total:\s*(\d+)'
)


def run_json_audit(script_rel: str, expected_status: str) -> tuple[bool, dict]:
    cmd = [sys.executable, str(ROOT / script_rel), 'static-audit']
    proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, check=False)
    payload: dict = {
        'command': ' '.join(['python3', script_rel, 'static-audit']),
        'exitCode': proc.returncode,
    }
    try:
        parsed = json.loads(proc.stdout)
        payload['result'] = parsed
        ok = (
            proc.returncode == 0
            and parsed.get('status') == expected_status
            and parsed.get('issueCount') == 0
        )
    except json.JSONDecodeError as err:
        payload['parseError'] = str(err)
        payload['stdout'] = proc.stdout.strip()
        payload['stderr'] = proc.stderr.strip()
        ok = False
    payload['passed'] = ok
    return ok, payload


def run_dotnet_tests() -> tuple[bool, dict]:
    cmd = [
        'dotnet',
        'test',
        str(CSPROJ.relative_to(ROOT)),
        '--configuration',
        'Release',
        '--nologo',
    ]
    proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, check=False)
    combined = f'{proc.stdout}\n{proc.stderr}'
    match = DOTNET_SUMMARY_RE.search(combined)
    counts = None
    if match:
        counts = {
            'failed': int(match.group(1)),
            'passed': int(match.group(2)),
            'skipped': int(match.group(3)),
            'total': int(match.group(4)),
        }
    ok = (
        proc.returncode == 0
        and counts is not None
        and counts['failed'] == 0
        and counts['passed'] > 0
    )
    payload = {
        'command': 'dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo',
        'exitCode': proc.returncode,
        'counts': counts,
        'passed': ok,
    }
    if not ok:
        payload['stdout'] = proc.stdout.strip()
        payload['stderr'] = proc.stderr.strip()
    return ok, payload


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        '--run-unity-editmode',
        action='store_true',
        help='If Temp/UnityLockfile is absent, run Tools/cz-s001-verify.py coop-domain-edit.',
    )
    args = parser.parse_args()

    s001_ok, s001_info = run_json_audit('Tools/cz-s001-verify.py', 'PASS_STATIC_AUDIT')
    s002_ok, s002_info = run_json_audit('Tools/cz-s002-verify.py', 'PASS_S002_STATIC_AUDIT')
    dotnet_ok, dotnet_info = run_dotnet_tests()

    lock_present = LOCKFILE.exists()
    unity_ok = True
    unity_stdout = None
    if lock_present:
        unity_status = 'SKIPPED_UNITY_LOCK'
    elif args.run_unity_editmode:
        cmd = [sys.executable, str(ROOT / 'Tools/cz-s001-verify.py'), 'coop-domain-edit']
        proc = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, check=False)
        unity_ok = proc.returncode == 0
        unity_status = 'PASS_OWNER_VERIFIED' if unity_ok else 'FAIL_OWNER_VERIFIED'
        unity_stdout = proc.stdout.strip()
    else:
        unity_status = 'SKIPPED_NOT_REQUESTED'

    bucket_a_ok = s001_ok and s002_ok and dotnet_ok
    all_ok = bucket_a_ok and unity_ok

    summary = {
        'timestampUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'steps': {
            'czS001StaticAudit': s001_info,
            'czS002StaticAudit': s002_info,
            'czDomainVerifyDotNet9': dotnet_info,
        },
        'unityLockfilePresent': lock_present,
        'unityEditModeBatch': unity_status,
        'overallStatus': 'PASS_BUCKET_A' if all_ok else 'FAIL_BUCKET_A',
    }
    if unity_stdout:
        summary['unityEditModeOutput'] = unity_stdout

    print(json.dumps(summary, indent=2))
    return 0 if all_ok else 1


if __name__ == '__main__':
    sys.exit(main())
