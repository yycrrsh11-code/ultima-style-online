import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
CONTROL_SOURCE = (
    ROOT
    / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Game/UI/Controls/Control.cs"
)
PACKET_SOURCE = (
    ROOT
    / "Assets/Scripts/ClassicUO/src/ClassicUO.Client/Network/PacketHandlers.cs"
)


class MobileControlRegressionTests(unittest.TestCase):
    def test_clear_preserves_mobile_close_button_child(self):
        source = CONTROL_SOURCE.read_text(encoding="utf-8")
        start = source.index("public virtual void Clear()")
        end = source.index("public T[] GetControls", start)
        clear_method = source[start:end]

        self.assertIn("foreach (Control c in Children)", clear_method)
        self.assertIn("if (c.IsMobileCloseButton())", clear_method)
        self.assertNotIn("if (IsMobileCloseButton())", clear_method)

    def test_reopening_a_map_closes_the_old_gump_for_that_item(self):
        source = PACKET_SOURCE.read_text(encoding="utf-8")
        start = source.index("private static void DisplayMap(")
        end = source.index("private static void OpenBook(", start)
        display_map = source[start:end]

        self.assertIn("UIManager.GetGump<MapGump>(serial)?.Dispose();", display_map)
        self.assertLess(
            display_map.index("UIManager.GetGump<MapGump>(serial)?.Dispose();"),
            display_map.index("MapGump gump = new MapGump"),
        )


if __name__ == "__main__":
    unittest.main()
