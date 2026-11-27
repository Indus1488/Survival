// Assets/Scripts/Utility/FpsCounter.cs
//
// Маленький счётчик FPS в правом верхнем углу. Полезен, чтобы видеть, как дождь, тени
// и будущие тяжёлые ассеты влияют на производительность.
// Добавьте на любой объект (например, на Environment). Ничего не меняет в игре.

using UnityEngine;

public class FpsCounter : MonoBehaviour
{
    public bool visible = true;
    [Min(8)] public int fontSize = 14;
    [Tooltip("Как часто обновлять число, секунд.")]
    [Min(0.1f)] public float updateInterval = 0.5f;

    float timeLeft;
    int frames;
    float accumulated;
    float fps;
    GUIStyle style;

    void Update()
    {
        // unscaledDeltaTime: счётчик честный, даже если Time.timeScale изменён
        accumulated += Time.unscaledDeltaTime;
        frames++;
        timeLeft -= Time.unscaledDeltaTime;

        if (timeLeft <= 0f)
        {
            fps = frames / Mathf.Max(0.0001f, accumulated);
            frames = 0;
            accumulated = 0f;
            timeLeft = updateInterval;
        }
    }

    void OnGUI()
    {
        if (!visible) return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight };
        }
        style.fontSize = fontSize;

        string text = fps.ToString("0") + " FPS  (" + (1000f / Mathf.Max(1f, fps)).ToString("0.0") + " мс)";
        var rect = new Rect(Screen.width - 212f, 12f, 200f, fontSize * 2f);

        style.normal.textColor = Color.black;
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, style);
        style.normal.textColor = fps >= 50f ? Color.white : (fps >= 30f ? Color.yellow : Color.red);
        GUI.Label(rect, text, style);
    }
}
