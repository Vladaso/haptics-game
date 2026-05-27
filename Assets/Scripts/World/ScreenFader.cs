using UnityEngine;

// Dead-simple full-screen black overlay driven by Alpha (0 = clear, 1 = black).
// Uses IMGUI so it works regardless of render pipeline and needs no assets — meant
// for one-shot transitions like walking through the portal into the ending.
public class ScreenFader : MonoBehaviour
{
    [Range(0f, 1f)] public float Alpha;

    private static Texture2D _tex;

    private void OnGUI()
    {
        if (Alpha <= 0f) return;

        if (_tex == null)
        {
            _tex = new Texture2D(1, 1);
            _tex.SetPixel(0, 0, Color.white);
            _tex.Apply();
        }

        Color prev = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, Mathf.Clamp01(Alpha));
        GUI.depth = -1000; // draw on top of everything
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _tex);
        GUI.color = prev;
    }
}
