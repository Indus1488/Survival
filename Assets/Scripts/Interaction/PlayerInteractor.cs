using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Вешается на Capsule (объект игрока).
// Пускает луч из камеры, находит объект впереди и по нажатию:
//   E          -> IInteractable.Interact
//   ЛКМ (зажав) -> IHittable.Hit (с задержкой между ударами)
public class PlayerInteractor : MonoBehaviour
{
    [Header("Ссылки (если пусто — найдутся сами)")]
    public Camera playerCamera;
    public Inventory inventory;

    [Header("Настройки")]
    public float reach = 3f;            // дальность взаимодействия, м
    public float hitCooldown = 0.5f;    // пауза между ударами, сек

    // Текст подсказки для HUD (пустой, если ничего не наведено)
    public string CurrentPrompt { get; private set; } = "";

    // Сообщения для HUD ("Инвентарь полон" и т.п.)
    public event Action<string> MessageRaised;

    IInteractable currentInteractable;
    IHittable currentHittable;
    float nextHitTime;

    void Awake()
    {
        if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>();
        if (playerCamera == null) playerCamera = Camera.main;
        if (inventory == null) inventory = GetComponent<Inventory>();
    }

    void OnDisable()
    {
        // Пока компонент выключен (например, открыто окно крафта), подсказки быть не должно
        CurrentPrompt = "";
        currentInteractable = null;
        currentHittable = null;
    }

    void Update()
    {
        if (playerCamera == null) return;

        FindTarget();
        BuildPrompt();

        var keyboard = Keyboard.current;
        var mouse = Mouse.current;

        if (keyboard != null && keyboard.eKey.wasPressedThisFrame && currentInteractable != null)
            currentInteractable.Interact(this);

        if (mouse != null && mouse.leftButton.isPressed && currentHittable != null && Time.time >= nextHitTime)
        {
            nextHitTime = Time.time + hitCooldown;
            currentHittable.Hit(this);
        }
    }

    void FindTarget()
    {
        currentInteractable = null;
        currentHittable = null;

        var origin = playerCamera.transform;
        var ray = new Ray(origin.position, origin.forward);
        var hits = Physics.RaycastAll(ray, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (var hit in hits)
        {
            if (hit.transform.IsChildOf(transform)) continue;   // не реагируем на самого игрока

            currentInteractable = hit.collider.GetComponentInParent<IInteractable>();
            currentHittable = hit.collider.GetComponentInParent<IHittable>();
            break;                                              // ближайший посторонний объект
        }
    }

    void BuildPrompt()
    {
        string prompt = "";

        if (currentHittable != null && !string.IsNullOrEmpty(currentHittable.HitPrompt))
            prompt = currentHittable.HitPrompt;

        if (currentInteractable != null && !string.IsNullOrEmpty(currentInteractable.Prompt))
            prompt += (prompt.Length > 0 ? "\n" : "") + currentInteractable.Prompt;

        CurrentPrompt = prompt;
    }

    public void Say(string text)
    {
        if (MessageRaised != null) MessageRaised(text);
    }
}
