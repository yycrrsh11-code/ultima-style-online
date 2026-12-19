#!/usr/bin/env python3
"""Install the mobile pet-training entry point without altering saved pet data."""
import argparse
import re
from pathlib import Path


def apply(root):
    pending = {}

    def edit(path, old, new):
        p = root / path
        if p not in pending:
            raw = p.read_bytes()
            pending[p] = (raw, raw.decode("utf-8-sig"))
        raw, src = pending[p]
        normalized = src.replace("\r\n", "\n")
        if normalized.count(new) == 1:
            return
        if normalized.count(old) != 1:
            raise RuntimeError("Unexpected or ambiguous pet training source: " + path)
        # Preserve untouched lines byte-for-byte, even on upstream files with
        # mixed CRLF/LF. Changing one anchor must not rewrite the whole file.
        pattern = r"\r?\n".join(re.escape(line) for line in old.split("\n"))
        match = re.search(pattern, src)
        if match is None:
            raise RuntimeError("Unable to map pet training source anchor: " + path)
        newline = "\r\n" if "\r\n" in match.group() else "\n"
        pending[p] = (raw, src[:match.start()] + new.replace("\n", newline) + src[match.end():])

    profile = "Scripts/Services/Pet Training/TrainingProfile.cs"
    edit(profile,
        "            if (ControlSlots < ControlSlotsMax)\n            {\n                TrainingPoints = AssignStartingTrainingPoints();",
        """            var def = PetTrainingHelper.GetTrainingDefinition(Creature);
            if (!HasBegunTraining && Creature.Controlled && !Creature.Summoned &&
                Creature.ControlMaster != null && def != null && def.Class != Class.Untrainable &&
                ControlSlots < ControlSlotsMax)
            {
                TrainingPoints = AssignStartingTrainingPoints();""")
    edit(profile,
        "            var ourDif = Creature.BardingDifficulty;",
        """            // Only live owner/pet combat against eligible wild creatures can train.
            Mobile owner = Creature.ControlMaster;
            if (!PetTrainingHelper.Enabled || !Creature.Controlled || Creature.Summoned ||
                Creature.Deleted || !Creature.Alive || Creature.IsDeadBondedPet || Creature.IsStabled ||
                owner == null || owner.Deleted || !owner.Alive || owner.NetState == null ||
                !owner.NetState.Running || owner.Map == null || owner.Map == Map.Internal ||
                owner.Map != Creature.Map || !owner.InRange(Creature, 18) ||
                bc == null || bc == Creature || bc.Deleted || !bc.Alive || bc.IsDeadBondedPet ||
                bc.Controlled || bc.Summoned || bc.IsStabled || bc.GetMaster() != null ||
                bc.Blessed || bc.IsInvulnerable || bc is BaseVendor || bc.Map != Creature.Map ||
                World.Loading || World.Saving || Core.Closing)
                return;

            var ourDif = Creature.BardingDifficulty;""")
    # Existing production patch already raises progress by 25%; install on
    # stock source too, but never compound the multiplier on repeated updates.
    edit(profile,
        "TrainingProgress = Math.Min(TrainingProgressMax, TrainingProgress + toGain);",
        "TrainingProgress = Math.Min(TrainingProgressMax, TrainingProgress + toGain * 1.25);")

    aos = "Scripts/Misc/AOS.cs"
    edit(aos,
        "                    if (from is BaseCreature && m is BaseCreature)\n                    {\n                        var profile = PetTrainingHelper.GetTrainingProfile((BaseCreature)from);",
        """                    if (totalDamage > 0 && from is BaseCreature && m is BaseCreature)
                    {
                        var profile = PetTrainingHelper.GetTrainingProfile((BaseCreature)from);""")

    gumps = "Scripts/Services/Pet Training/Gumps.cs"
    edit(gumps,
        """            if (Creature == null || Creature.Map == null || Creature.Map == Map.Internal || !Creature.Alive || Creature.Deleted || Creature.IsDeadBondedPet)
                id = 0;

            switch (id)""",
        """            if (Creature == null || Creature.Map == null || Creature.Map == Map.Internal || !Creature.Alive || Creature.Deleted || Creature.IsDeadBondedPet)
                id = 0;

            if (id != 0 && (!PetTrainingHelper.Enabled || !User.Alive ||
                User.NetState == null || !User.NetState.Running ||
                !Creature.Controlled || Creature.Summoned || Creature.IsStabled ||
                Creature.ControlMaster != User || Creature.Map != User.Map ||
                !User.InRange(Creature, 8) || !User.CanSee(Creature) || !User.InLOS(Creature)))
                return;

            switch (id)""")
    edit(gumps,
        "                    if (trainProfile.HasBegunTraining)\n                    {\n                        if (!trainProfile.HasRecievedControlSlotWarning)",
        "                    if (trainProfile.CanApplyOptions)\n                    {\n                        if (!trainProfile.HasRecievedControlSlotWarning)")
    # The existing taming_guard_patch.py already revalidates ownership,
    # session, skill, cost, slots and scroll at final confirmation. Do not
    # replace its callback or invalidate its idempotency anchors.

    # Keep the native option controls and art; translate the key actions
    # and category labels without relying on a particular client cliloc.
    translations = [
        ("AddHtmlLocalized(47, 270, 160, 18, 1157491, 0xC8, false, false);", 'AddHtml(47, 270, 160, 18, "펫 훈련 진행도", false, false);'),
        ("AddHtmlLocalized(73, 300, 160, 18, 1157492, false, false);", 'AddHtml(73, 300, 160, 18, "훈련 포인트 배분", false, false);'),
        ("AddHtmlLocalized(47, 270, 160, 18, 1157487, 0xC8, false, false);", 'AddHtml(47, 270, 160, 18, "동물 훈련 시작", false, false);'),
        ("AddHtmlLocalized(0, 11, 574, 18, 1157485, false, false);", 'AddHtml(0, 11, 574, 18, Center("동물 훈련 포인트 배분"), false, false);'),
        ('AddHtml(35, 493, 126, 20, Center("CANCEL"), false, false);', 'AddHtml(35, 493, 126, 20, Center("닫기"), false, false);'),
        ('AddHtml(220, 493, 126, 20, Center("PLAN"), false, false);', 'AddHtml(220, 493, 126, 20, Center("육성 계획"), false, false);'),
        ('AddHtml(410, 493, 126, 20, Center("INFO"), false, false);', 'AddHtml(410, 493, 126, 20, Center("도움말"), false, false);'),
    ]
    for old, new in translations:
        edit(gumps, old, new)
    for width, loc, name in [
        (150, 3010049, "능력치"), (180, 1114254, "저항"),
        (180, 1157495, "마법 숙련 상한"), (180, 1157496, "전투 숙련 상한"),
        (180, 1157481, "마법 계열"), (180, 1157480, "특수능력"),
        (180, 1157479, "특수 공격"), (180, 1157482, "광역 효과"),
    ]:
        edit(gumps,
            f"AddHtmlLocalized(75, y + 2, {width}, 16, {loc}, false, false);",
            f'AddHtml(75, y + 2, {width}, 16, "{name}", false, false);')

    hunt = "Scripts/Custom/AutoHuntPets.cs"
    edit(hunt,
        """                AddBackground(0, 0, 340, 450, 5054);
                AddLabel(18,414,63,"현재 상태  " + AutoHuntPets.HuntStatus(p));""",
        """                AddBackground(0, 0, 340, 486, 5054);
                Button(18, 410, 26, "동행 펫 훈련");
                AddLabel(18,448,63,"현재 상태  " + AutoHuntPets.HuntStatus(p));""")
    pet_case = """                    case 25: owner.SendGump(new CommonGump(owner)); return;
                    case 26: MobilePetTraining.Open(owner); return;
                    case 28: f.LootMode = (f.LootMode + 1) % 4; break;
                    default: return;"""
    # A maintenance run may encounter the later mastery patch already applied.
    # Treat that complete final switch as installed rather than rejecting it.
    final_case = """                    case 25: owner.SendGump(new CommonGump(owner)); return;
                    case 26: MobilePetTraining.Open(owner); return;
                    case 27: MobileMastery.Open(owner); return;
                    case 28: f.LootMode = (f.LootMode + 1) % 4; break;
                    default: return;"""
    if final_case not in pending[root / hunt][1].replace("\r\n", "\n"):
        edit(hunt,
            """                    case 25: owner.SendGump(new CommonGump(owner)); return;
                    case 28: f.LootMode = (f.LootMode + 1) % 4; break;
                    default: return;""",
            pet_case)

    # Verify all anchors before changing any file.
    for p, (raw, src) in pending.items():
        data = src.encode("utf-8-sig" if raw.startswith(b"\xef\xbb\xbf") else "utf-8")
        if data != raw:
            p.write_bytes(data)
    print("Mobile pet training: entry point, labels and combat validation installed.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("--apply", action="store_true", required=True)
    apply(parser.parse_args().root)
