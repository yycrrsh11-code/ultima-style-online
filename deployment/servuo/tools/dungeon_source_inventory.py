#!/usr/bin/env python3
"""Inventory installed ServUO XML definitions, not live spawners.
Usage: python3 dungeon_source_inventory.py /srv/servuo > dungeon-inventory.json
No game commands, writes, spawn creation, teleport changes or save access.
"""
import argparse
import collections
import json
import pathlib
import re
import subprocess
import xml.etree.ElementTree as ET


def integer(value):
    try:
        return int(value)
    except (ValueError, TypeError):
        return None


def regions_from(root):
    regions = collections.defaultdict(list)
    def visit(node, facet, inherited_name=None, inherited_priority=0, depth=0):
        name = node.get("name") or inherited_name
        priority = integer(node.get("priority"))
        if priority is None:
            priority = inherited_priority
        if name:
            rects = []
            for rect in node.findall("rect"):
                bounds = tuple(integer(rect.get(k)) for k in ("x", "y", "width", "height"))
                if all(v is not None for v in bounds) and bounds[2] > 0 and bounds[3] > 0:
                    rects.append(bounds)
            if rects:
                regions[facet].append((priority, depth, name, rects))
        for child in node.findall("region"):
            visit(child, facet, name, priority, depth + 1)
    for facet in root.findall("Facet"):
        for node in facet.findall("region"):
            visit(node, facet.get("name"), depth=0)
    return regions


def locate(regions, facet, x, y):
    if x is None or y is None:
        return None
    matches = [(priority, depth, name) for priority, depth, name, rects in regions.get(facet, [])
               if any(a <= x < a+w and b <= y < b+h for a,b,w,h in rects)]
    if not matches:
        return None
    best = max((priority, depth) for priority, depth, _ in matches)
    names = sorted({name for priority, depth, name in matches if (priority, depth) == best})
    return names[0] if len(names) == 1 else None


def object_names(record):
    # Objects2 encodes :OBJ= separators and per-entry :MX=... options.
    # Keep other syntax as raw definitions, never interpret it as a creature.
    raw = record.findtext("Objects2") or record.findtext("Objects") or ""
    entries = re.split(r":OBJ=", raw)
    simple = set()
    for entry in entries:
        candidate = entry.split(":", 1)[0].strip()
        if re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", candidate):
            simple.add(candidate)
    return sorted(simple), raw


def inventory(root):
    errors = []
    regions = regions_from(ET.parse(root / "Data/Regions.xml").getroot())
    groups = {}
    files = sorted((root / "Spawns").rglob("*.xml"))
    seen_ids = set()
    duplicates = 0
    unassigned = 0
    for path in files:
        try:
            tree = ET.parse(path).getroot()
        except (ET.ParseError, OSError) as exc:
            errors.append({"file": str(path.relative_to(root)), "error": str(exc)})
            continue
        records = tree.findall(".//Points")
        if not records:
            errors.append({"file": str(path.relative_to(root)), "error": "No Points records; unsupported or empty schema"})
        for record in records:
            uid = record.findtext("UniqueId")
            # Do not silently discard duplicate records; retain provenance.
            if uid and uid in seen_ids:
                duplicates += 1
            if uid:
                seen_ids.add(uid)
            facet = record.findtext("Map") or "UNKNOWN"
            x, y, z = (integer(record.findtext(k)) for k in ("CentreX", "CentreY", "CentreZ"))
            region = locate(regions, facet, x, y)
            if region is None:
                unassigned += 1
            key = (facet, region or "UNASSIGNED")
            group = groups.setdefault(key, {"facet": facet, "region": region, "spawners": [], "object_type_candidates": set()})
            names, raw = object_names(record)
            group["object_type_candidates"].update(names)
            group["spawners"].append({"file": str(path.relative_to(root)), "id": uid,
                "name": record.findtext("Name"), "center": [x,y,z], "raw_objects": raw,
                "configured_max_count": integer(record.findtext("MaxCount")),
                "configured_running": record.findtext("IsRunning")})
    champions = []
    try:
        for spawn in ET.parse(root / "Config/ChampionSpawns.xml").getroot().findall("spawn"):
            champions.append({"name": spawn.get("name"), "group": spawn.get("group"),
                "type": spawn.get("type"), "locations": [dict(v.attrib) for v in spawn.findall("location")]})
    except (ET.ParseError, OSError) as exc:
        errors.append({"file": "Config/ChampionSpawns.xml", "error": str(exc)})
    result = []
    for key in sorted(groups):
        group = groups[key]
        group["object_type_candidates"] = sorted(group["object_type_candidates"])
        result.append(group)
    try:
        revision = subprocess.check_output(["git", "-C", str(root), "rev-parse", "HEAD"], text=True, stderr=subprocess.DEVNULL).strip()
    except (OSError, subprocess.CalledProcessError):
        revision = None
    return {"source_revision": revision, "source_only": True, "live_verified": False,
        "limitations": ["Region association is a 2D center-point approximation, not runtime Region.Find.",
            "Object names are candidates; NPCs, items, and directives are not verified monsters.",
            "No safe destination coordinates, creature stats, loot probabilities or reward eligibility are inferred.",
            "Champion group/type definitions are not proof of activation or rewards."],
        "xml_files": len(files), "duplicate_ids": duplicates, "unassigned_records": unassigned,
        "errors": errors, "areas": result, "champion_definitions": champions}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source_root", type=pathlib.Path)
    args = parser.parse_args()
    if not (args.source_root / "Spawns").is_dir():
        parser.error("Spawns directory not found")
    print(json.dumps(inventory(args.source_root), ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
