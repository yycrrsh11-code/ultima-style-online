using UnityEngine;
using UnityEngine.UI;

/// <summary>Applies the bundled Korean-capable font to Unity's front-end text controls.</summary>
public static class KoreanUiFont
{
    private static Font koreanFont;

    private static Font Font
    {
        get
        {
            if (koreanFont == null)
            {
                koreanFont = Resources.Load<Font>("Fonts/UltimaKoreanUI-Regular");
            }

            return koreanFont;
        }
    }

    public static void ApplyToScene()
    {
        var font = Font;
        if (font == null)
        {
            Debug.LogError("Bundled Korean UI font was not found in Resources/Fonts.");
            return;
        }

        foreach (var text in Object.FindObjectsOfType<Text>(true))
        {
            if (text != null && text.gameObject.scene.IsValid())
            {
                text.font = font;
            }
        }
    }

    public static void ApplyToHierarchy(GameObject root)
    {
        var font = Font;
        if (root == null || font == null)
        {
            return;
        }

        foreach (var text in root.GetComponentsInChildren<Text>(true))
        {
            if (text != null)
            {
                text.font = font;
            }
        }
    }
}
