import hashlib
import os
import subprocess
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).resolve().parents[1] / "diagnose-readonly.sh"


class ReadOnlyDiagnosticsTests(unittest.TestCase):
    def test_reports_configured_caps_and_labels_world_runtime_unknown(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp) / "servuo"
            stub_bin = Path(temp) / "bin"
            stub_bin.mkdir()

            def write(relative, content):
                path = root / relative
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(content, encoding="utf-8")
                return path

            write(
                "Config/PlayerCaps.cfg",
                "SkillCap=1000\nTotalSkillCap=12000\nTotalStatCap=225\n"
                "StrCap=125\nDexCap=125\nIntCap=125\n",
            )
            write("Config/Expansion.cfg", "CurrentExpansion=EJ\n")
            write("Config/ChampionSpawns.xml", "<spawns />\n")
            write("Config/Champions.cfg", "Enabled=True\n")
            write('Server/Mobile.cs', 'm_Skills.Cap = Config.Get("PlayerCaps.TotalSkillCap", 12000)')
            write("Scripts/Items/Consumables/PowerScroll.cs", "this.Value > 120.0")
            write(
                "Scripts/Services/Pet Training/PetTrainingHelper.cs",
                "public static bool Enabled { get { return Core.TOL; } }",
            )
            write("Scripts/Spells/SkillMasteries/Bard.cs", "SkillMasteries SkillMasteryPrimer")
            write("Scripts/Misc/SkillCheck.cs", "SkillName.Imbuing")
            write("Scripts/Items/Addons/SoulForge.cs", "class SoulForge {}")
            write("Scripts/Items/Tools/Runic.cs", "spellbook.Slayer = GetRandomSlayer()")
            for name in ("CuSidhe", "GreaterDragon", "RuneBeetle", "Hiryu", "Nightmare"):
                write(f"Scripts/Mobiles/{name}.cs", f"class {name} {{}}")
            write("Spawns/trammel.xml", "<Objects>CuSidhe GreaterDragon RuneBeetle Hiryu Nightmare</Objects>")
            write("Scripts/Items/Rewards.cs", "WizardsCrystalGlasses PendantOfTheMagi CrystallineRing GwennosHarp IolosLute")
            write("Saves/Misc/SpawnerPresistence.bin", "state")
            write("ServUO.exe", "fixture")
            write("Scripts.dll", "fixture")

            systemctl = stub_bin / "systemctl"
            systemctl.write_text(
                "#!/bin/sh\n"
                "case \"$1\" in\n"
                "  is-active) echo active ;;\n"
                "  show) echo '2026-12-13 00:00:00 UTC' ;;\n"
                "esac\n",
                encoding="utf-8",
            )
            systemctl.chmod(0o755)
            ss = stub_bin / "ss"
            ss.write_text("#!/bin/sh\necho 'LISTEN 0 32 0.0.0.0:2593 0.0.0.0:*'\n", encoding="utf-8")
            ss.chmod(0o755)

            before = {}
            for path in root.rglob("*"):
                if path.is_file():
                    before[path.relative_to(root)] = hashlib.sha256(path.read_bytes()).hexdigest()

            env = os.environ.copy()
            env["PATH"] = f"{stub_bin}:{env['PATH']}"
            result = subprocess.run(
                ["bash", str(SCRIPT), str(root)],
                env=env,
                text=True,
                capture_output=True,
                check=False,
            )

            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
            self.assertIn("TotalSkillCap=12000 [OK]", result.stdout)
            self.assertIn("Pet training implementation/gate: present", result.stdout)
            self.assertIn("Live in-memory NPC, creature, champion and spawner counts: NOT OBSERVABLE", result.stdout)
            after = {
                path.relative_to(root): hashlib.sha256(path.read_bytes()).hexdigest()
                for path in root.rglob("*")
                if path.is_file()
            }
            self.assertEqual(after, before)


if __name__ == "__main__":
    unittest.main()
