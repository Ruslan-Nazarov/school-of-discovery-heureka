#!/usr/bin/env python3
"""Validate the agent development package. Optional package: jsonschema.
Usage: python reference/validate_package.py
"""
import json
import re
import sys
from pathlib import Path
from subprocess import run
R=Path(__file__).resolve().parents[1]
MANDATORY=['README.md']+[f'{i:02d}_{name}.md' for i,name in [
 (0,'PRODUCT_SPEC'),(1,'GAMEPLAY_AND_LEARNING'),(2,'SCIENCE_ENGINE'),
 (3,'AI_RESEARCHERS'),(4,'HISTORY_CONTENT'),(5,'DESIGN_UX'),
 (6,'ARCHITECTURE_STORAGE'),(7,'QA_ACCEPTANCE'),(8,'AGENT_BRIEF'),
 (9,'EXPERIMENT_CATALOG'),(10,'SOURCES_AND_DECISIONS'),(11,'RISKS_AND_KPIS')]]
for file in MANDATORY:
 assert (R/file).is_file(), f'Missing {file}'
print('DOCUMENT CHECK: PASS',len(MANDATORY))
catalog=(R/'09_EXPERIMENT_CATALOG.md').read_text(encoding='utf8')
found=re.findall(r'\*\*E(\d{2})\.',catalog)
assert found==[f'{i:02}' for i in range(1,25)],found
print('CATALOG CHECK: PASS 24 distinct experiments')
try:
 from jsonschema import Draft202012Validator,FormatChecker
except ImportError:
 print('SCHEMA CHECK: SKIPPED (pip install jsonschema)')
else:
 pairs=[('scenario-v1.schema.json','pendulum_1600.scenario.json'),
 ('experiment-v1.schema.json','pendulum_run_example.json'),
 ('agent-action-v1.schema.json','agent_prediction_example.json'),
 ('evidence-v1.schema.json','evidence_example.json'),
 ('world-archive-v1.schema.json','world_archive_example.json')]
 for a,b in pairs:
  s=json.loads((R/'schemas'/a).read_text(encoding='utf8'))
  d=json.loads((R/'examples'/b).read_text(encoding='utf8'))
  Draft202012Validator.check_schema(s)
  Draft202012Validator(s,format_checker=FormatChecker()).validate(d)
 print('JSON SCHEMA CHECK: PASS',len(pairs))
p=run([sys.executable, str(R/'reference/reference_pendulum.py')],capture_output=True,text=True)
print(p.stdout.strip())
if p.returncode:
 print(p.stderr)
 raise SystemExit(p.returncode)
print('PACKAGE VALIDATION: PASS')
