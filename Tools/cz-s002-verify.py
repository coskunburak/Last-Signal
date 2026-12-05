#!/usr/bin/env python3
"""S002 Co-op Zombies v2.0 verification runner: static-audit (offline) + Unity Editor gates."""
import argparse
import datetime
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]

FORBIDDEN_RUNTIME_REFS = (
    'LastSignal.Runtime',
    'LastSignal.MotionCore',
    'MotionCore.Vehicle.Core',
)

FORBIDDEN_RUNTIME_TOKENS = (
    'LastSignal.Vehicles',
    'LastSignal.WorldCells',
    'LastSignal.Gathering',
    'LastSignal.Forest',
    'UnityEngine.Input.',
)


def run_static_audit() -> int:
    issues = []

    domain_dir = ROOT / 'Assets/LastSignal/Scripts/CoopZombies/Domain'
    runtime_dir = ROOT / 'Assets/LastSignal/Scripts/CoopZombies/Runtime'
    editor_dir = ROOT / 'Assets/LastSignal/Scripts/CoopZombies/Editor'
    tests_dir = ROOT / 'Assets/LastSignal/Scripts/Tests/CoopZombies'

    for req in (
        domain_dir / 'NetcodeProtocol.cs',
        domain_dir / 'LagCompensationBuffer.cs',
        domain_dir / 'ICoopNetworkTransport.cs',
        domain_dir / 'CoopWeaponLoadoutDomain.cs',
        runtime_dir / 'LastSignal.CoopZombies.Runtime.asmdef',
        runtime_dir / 'ConditionalTransportAdapters.cs',
        runtime_dir / 'CoopNetcodeSpikeHarness.cs',
        runtime_dir / 'ArtBenchmarkController.cs',
        runtime_dir / 'CoopPolygonThemeCatalog.cs',
        runtime_dir / 'CoopInteractable.cs',
        runtime_dir / 'CoopBarricadeWindow.cs',
        runtime_dir / 'CoopZoneDoor.cs',
        runtime_dir / 'CoopWallBuy.cs',
        runtime_dir / 'CoopSupplyBox.cs',
        runtime_dir / 'CoopPowerGenerator.cs',
        runtime_dir / 'CoopPerkMachine.cs',
        runtime_dir / 'CoopOverclockBench.cs',
        runtime_dir / 'CoopExfilRadio.cs',
        runtime_dir / 'CoopZombieAgent.cs',
        runtime_dir / 'CoopZombieMatchController.cs',
        runtime_dir / 'CoopPlayerController.cs',
        runtime_dir / 'CoopZombiesHud.cs',
        editor_dir / 'LastSignal.CoopZombies.Editor.asmdef',
        editor_dir / 'CoopS002AuthoringMenu.cs',
        editor_dir / 'CoopZombiesArenaAuthoringMenu.cs',
        tests_dir / 'NetcodeSpikeCodecTests.cs',
        tests_dir / 'LagCompensationBufferTests.cs',
        tests_dir / 'CoopWeaponLoadoutTests.cs',
    ):
        if not req.is_file():
            issues.append(f'Missing S002 file: {req.relative_to(ROOT)}')

    rt_asm = runtime_dir / 'LastSignal.CoopZombies.Runtime.asmdef'
    if rt_asm.is_file():
        data = json.loads(rt_asm.read_text(encoding='utf-8'))
        for ref in data.get('references', []):
            if ref in FORBIDDEN_RUNTIME_REFS:
                issues.append(f'Forbidden reference "{ref}" in {rt_asm.name}')
        vdefs = {v.get('name'): v.get('define') for v in data.get('versionDefines', [])}
        if vdefs.get('com.unity.netcode.gameobjects') != 'LS_HAS_NGO':
            issues.append('Missing LS_HAS_NGO versionDefine in CoopZombies.Runtime.asmdef')

    for cs in list(runtime_dir.glob('*.cs')) + list(editor_dir.glob('*.cs')):
        txt = cs.read_text(encoding='utf-8')
        for tok in FORBIDDEN_RUNTIME_TOKENS:
            if tok in txt:
                issues.append(f'Forbidden token "{tok}" in {cs.name}')

    result = {
        'gate': 's002-static-audit',
        'timestampUtc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
        'runtimeFilesChecked': len(list(runtime_dir.glob('*.cs'))),
        'editorFilesChecked': len(list(editor_dir.glob('*.cs'))),
        'issueCount': len(issues),
        'issues': issues,
        'status': 'PASS_S002_STATIC_AUDIT' if not issues else 'FAIL_S002_STATIC_AUDIT',
    }
    print(json.dumps(result, indent=2))
    return 0 if not issues else 1


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('gate', choices=['static-audit'])
    parser.parse_args()
    return run_static_audit()


if __name__ == '__main__':
    sys.exit(main())
