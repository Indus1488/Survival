// Assets/Scripts/FirstPersonHideHead.cs
//
// Прячет голову, кепку и т.п. от камеры игрока (вид от первого лица), чтобы при прыжке,
// наклоне или анимации не была видна макушка или внутренность головы.
// Меши продолжают отбрасывать тень (ShadowsOnly), поэтому тень персонажа остаётся целой.
//
// Скрипт не меняет PlayerMovement, камеру и анимации: он только переключает режим теней
// у подходящих рендереров. Повесьте на объект Capsule (или на модель SK_Military_Survivalist).

using UnityEngine;
using UnityEngine.Rendering;

public class FirstPersonHideHead : MonoBehaviour
{
    [Tooltip("Рендереры, в имени которых есть любое из этих слов (без учёта регистра), будут скрыты от камеры.")]
    public string[] nameKeywords = { "Head", "Cap", "Hair", "Hat", "Helmet", "Face" };

    [Tooltip("Писать в Console, какие меши были скрыты (удобно для проверки).")]
    public bool logHidden = true;

    void Start()
    {
        Apply();
    }

    [ContextMenu("Применить сейчас")]
    public void Apply()
    {
        var renderers = GetComponentsInChildren<Renderer>(true);
        int count = 0;

        foreach (var r in renderers)
        {
            if (!(r is SkinnedMeshRenderer) && !(r is MeshRenderer)) continue;
            if (!MatchesKeyword(r.gameObject.name)) continue;

            r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;   // не виден камере, тень остаётся
            count++;
            if (logHidden) Debug.Log("[FirstPersonHideHead] Скрыт от камеры: " + r.gameObject.name, r.gameObject);
        }

        if (count == 0)
            Debug.LogWarning("[FirstPersonHideHead] Не найдено ни одного подходящего меша. " +
                             "Проверьте, что скрипт стоит на родителе модели, и список слов nameKeywords.");
    }

    bool MatchesKeyword(string objectName)
    {
        foreach (var k in nameKeywords)
        {
            if (string.IsNullOrEmpty(k)) continue;
            if (objectName.IndexOf(k, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }
}
