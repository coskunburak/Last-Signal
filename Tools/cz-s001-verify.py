#!/usr/bin/env python3
"""S001 Co-op Zombies v2.0 verification runner: static-audit (offline) + Unity Editor gates (owner-run)."""
import argparse
import datetime
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_UNITY = Path('/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity')

FORBIDDEN_DOMAIN_TOKENS = (
    'using UnityEngine',
    'using UnityEditor',
    'LastSignal.Vehicles',
    'LastSignal.WorldCells',
    'LastSignal.Gathering',
    'LastSignal.Forest',
    'LastSignal.Regions',
    'LastSignal.VisualSlice',
)

STALE_ROOT_PATTERNS = (
    'mono_crash.',
    'patch.cs',
    'patch.py',
    'patch2.py',
    'patch3.py',
    'patch_combat.sh',
    'patch_methods.sh',
    'run_logic.cs',
    'test_linecast.cs',
    'EditModeRegression.xml',
    'PlayModeRegression.xml',
    'full-editmode-post-integrity.xml',
    'full-playmode-post-integrity.xml',
)

GATES = {
    'static-audit': ('Static', []),
    'coop-domain-edit': ('EditMode', ['LastSignal.CoopZombies.Tests']),
    'full-edit': ('EditMode', ['LastSignal.CoopZombies.Tests']),
}


def run_static_audit() -> int:
    issues = []

    # 1. Root hygiene check
    for entry in ROOT.iterdir():
        name = entry.name
        for pat in STALE_ROOT_PATTERNS:
            if name == pat or (pat.endswith('.') and name.startswith(pat)):
                issues.append(f'Stale root artifact present: {name}')

    # 2. Manifest URP lock / zero HDRP
    manifest_path = ROOT / 'Packages/manifest.json'
    if not manifest_path.is_file():
        issues.append('Missing Packages/manifest.json')
    else:
        manifest_txt = manifest_path.read_text(encoding='utf-8')
        if 'com.unity.render-pipelines.universal' not in manifest_txt:
            issues.append('Missing URP package in Packages/manifest.json')
        if 'com.unity.render-pipelines.high-definition' in manifest_txt:
            issues.append('HDRP package still present in Packages/manifest.json')

    # 3. Pure C# Domain assembly & boundary check
    asmdef_path = ROOT / 'Assets/LastSignal/Scripts/CoopZombies/Domain/LastSignal.CoopZombies.Domain.asmdef'
    if not asmdef_path.is_file():
        issues.append('Missing LastSignal.CoopZombies.Domain.asmdef')
    else:
        asm = json.loads(asmdef_path.read_text(encoding='utf-8'))
        if asm.get('noEngineReferences') is not True:
            issues.append('LastSignal.CoopZombies.Domain.asmdef must set noEngineReferences=true')
        if asm.get('references'):
            issues.append('LastSignal.CoopZombies.Domain.asmdef must have empty references[]')

    domain_dir = ROOT / 'Assets/LastSignal/Scripts/CoopZombies/Domain'
    cs_files = sorted(domain_dir.glob('*.cs')) if domain_dir.is_dir() else []
    if len(cs_files) < 4:
        issues.append('Expected >= 4 Pure C# Domain files in CoopZombies/Domain')
    for cs in cs_files:
        txt = cs.read_text(encoding='utf-8')
        for tok in FORBIDDEN_DOMAIN_TOKENS:
            if tok in txt:
                issues.append(f'Forbidden token "{tok}" in {cs.name}')

    # 4. Surgical legacy monolith removal + decoupled Runtime hygiene check (ADR-008)
    for retired in (
        'Assets/LastSignal/Scripts/Runtime/Loot',
        'Assets/LastSignal/Scripts/Runtime/Inventory',
        'Assets/LastSignal/Scripts/Runtime/Vehicles',
        'Assets/LastSignal/Scripts/Runtime/Forest',
        'Assets/LastSignal/Scripts/Runtime/Gathering',
        'Assets/LastSignal/Scripts/Runtime/WorldCells',
        'Assets/LastSignal/Scripts/Runtime/WorldTime',
        'Assets/LastSignal/Scripts/Runtime/Regions',
        'Assets/LastSignal/Scripts/Runtime/VisualSlice',
        'Assets/LastSignal/Scripts/Runtime/Shelter',
        'Assets/LastSignal/Scripts/Runtime/Session',
        'Assets/LastSignal/Scripts/Runtime/Player/PlayerSurvival.cs',
        'Assets/LastSignal/Scripts/Integrations',
        'Assets/ThirdParty/Loot',
        'Assets/ThirdParty/Vehicles',
        'Assets/ThirdParty/Realistic Tree',
    ):
        if (ROOT / retired).exists():
            issues.append(f'Retired open-world/loot/survival path still present: {retired}')

    runtime_root = ROOT / 'Assets/LastSignal/Scripts/Runtime'
    if runtime_root.is_dir():
        forbidden_rt = (
            'LastSignal.Loot', 'LastSignal.Inventory', 'LastSignal.Vehicles',
            'LastSignal.Gathering', 'LastSignal.Forest', 'LastSignal.WorldCells',
            'LastSignal.WorldTime', 'LastSignal.Regions', 'LastSignal.VisualSlice',
            'PlayerSurvival', 'UnityEngine.Rendering.HighDefinition', 'MotionCore', 'SessionFlow',
        )
        for cs in sorted(runtime_root.rglob('*.cs')):
            txt = cs.read_text(encoding='utf-8')
            for tok in forbidden_rt:
                if tok in txt:
                    issues.append(f'Forbidden legacy token "{tok}" in {cs.relative_to(ROOT)}')

    # 5. .gitignore rules
    gi_path = ROOT / '.gitignore'
    if gi_path.is_file():
        gi = gi_path.read_text(encoding='utf-8')
        for rule in ('mono_crash.*', '/patch*.py', '/*.xml'):
            if rule not in gi:
                issues.append(f'Missing .gitignore rule: {rule}')

    result = {
        'gate': 'static-audit',
        'timestampUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'domainFilesChecked': len(cs_files),
        'issueCount': len(issues),
        'issues': issues,
        'status': 'PASS_STATIC_AUDIT' if not issues else 'FAIL_STATIC_AUDIT',
    }
    print(json.dumps(result, indent=2))
    return 0 if not issues else 1


def require_editor_closed(parser):
    lock = ROOT / 'Temp/UnityLockfile'
    if lock.exists():
        parser.error('Unity Editor appears to be open (Temp/UnityLockfile exists). Close Unity before running batchmode tests.')


def run_unity_gate(gate: str, unity_path: Path) -> int:
    spec = GATES[gate]
    platform = spec[0]
    assemblies = spec[1]
    test_filter = spec[2] if len(spec) > 2 else None

    if not unity_path.is_file() or not os.access(unity_path, os.X_OK):
        print(f'Unity executable not found or not executable: {unity_path}', file=sys.stderr)
        return 127

    ev_base = ROOT / 'Docs/06_Implementation_Records/S001_Foundation/Evidence'
    ev_base.mkdir(parents=True, exist_ok=True)
    stamp = datetime.datetime.now(datetime.timezone(datetime.timedelta(hours=3))).strftime('%Y%m%d-%H%M%S')
    run_dir = Path(tempfile.mkdtemp(prefix=f'OWNER-{stamp}-{gate}-', dir=ev_base))

    cmd = [
        str(unity_path),
        '-batchmode',
        '-projectPath', str(ROOT),
        '-runTests',
        '-testPlatform', platform,
        '-assemblyNames', ';'.join(assemblies),
        '-testResults', str(run_dir / 'tests.xml'),
        '-logFile', str(run_dir / 'unity.log'),
    ]
    if test_filter:
        cmd.extend(['-testFilter', test_filter])

    print('Evidence:', run_dir, flush=True)
    proc = subprocess.run(cmd, cwd=ROOT, check=False)
    summary = {'gate': gate, 'unityExitCode': proc.returncode, 'status': 'FAIL_OWNER_VERIFIED'}
    passed = False
    try:
        report = ET.parse(run_dir / 'tests.xml').getroot()
        summary['tests'] = dict(report.attrib)
        passed = (
            proc.returncode == 0
            and report.get('result') == 'Passed'
            and int(report.get('total', '0')) > 0
            and int(report.get('failed', '0')) == 0
            and int(report.get('skipped', '0')) == 0
        )
    except (OSError, ET.ParseError, ValueError) as err:
        summary['resultError'] = str(err)

    if passed:
        summary['status'] = 'PASS_OWNER_VERIFIED'
    (run_dir / 'result.json').write_text(json.dumps(summary, indent=2) + '\n', encoding='utf-8')
    print(summary['status'], '->', run_dir)
    return proc.returncode if proc.returncode != 0 else (0 if passed else 1)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('gate', choices=sorted(GATES.keys()))
    parser.add_argument('--unity', type=Path, default=DEFAULT_UNITY)
    args = parser.parse_args()

    if args.gate == 'static-audit':
        return run_static_audit()

    require_editor_closed(parser)
    return run_unity_gate(args.gate, args.unity)


if __name__ == '__main__':
    sys.exit(main())
