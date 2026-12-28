#!/usr/bin/env python3
"""Fails the build when line coverage of the business layers drops below a threshold.

Usage: check-coverage.py <directory with coverage.cobertura.xml files> <minimum percent>

Only the Domain and Application assemblies are measured. Every report found (unit and integration tests) is merged:
a line counts once, and is covered when any of them ran it.
"""
import glob
import sys
import xml.etree.ElementTree as ET

MEASURED = {"Domain", "Application"}

directory, minimum = sys.argv[1], float(sys.argv[2])

hit = {}  # (file, line number) -> ran in any report
for path in glob.glob(f"{directory}/**/coverage.cobertura.xml", recursive=True):
    for package in ET.parse(path).getroot().iter("package"):
        if package.get("name") not in MEASURED:
            continue
        for cls in package.iter("class"):
            for line in cls.iter("line"):
                key = (cls.get("filename"), line.get("number"))
                hit[key] = hit.get(key, False) or int(line.get("hits", "0")) > 0

valid = len(hit)
covered = sum(hit.values())

if valid == 0:
    sys.exit("No coverage data found - did the tests run with --collect:'XPlat Code Coverage'?")

percent = 100.0 * covered / valid
print(f"Domain + Application line coverage: {percent:.1f}% ({covered}/{valid} lines), minimum {minimum:.1f}%")

if percent < minimum:
    sys.exit(f"Coverage {percent:.1f}% is below the required {minimum:.1f}%")
