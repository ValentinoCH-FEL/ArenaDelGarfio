using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Etiqueta que flota encima de cada personaje con su nombre, del color de su bando.
// (Antes era una barra de vida, pero con el garfio de un golpe la vida ya no se ve:
//  lo útil es saber quién es quién, sobre todo en partidas de 2 a 4 personas.)
public class WorldHealthBar : MonoBehaviour
{
    [SerializeField] Image fill;
    static readonly Color allyColor = new Color(0.45f, 0.75f, 1f);
    static readonly Color enemyColor = new Color(1f, 0.45f, 0.4f);

    Camera cam;
    Unit unit;
    TextMeshProUGUI label;
    string shown;

    void Start()
    {
        cam = Camera.main;
        unit = GetComponentInParent<Unit>();

        // La placa: fondo oscuro translúcido, sin relleno
        var rt = (RectTransform)transform;
        rt.sizeDelta = new Vector2(300f, 64f);
        if (fill != null) fill.enabled = false;
        // Encima de todo el mapa (el suelo y los sprites usan órdenes de dibujo altos)
        Canvas canvas = GetComponent<Canvas>();
        if (canvas != null) canvas.sortingOrder = 30000;
        foreach (Image img in GetComponentsInChildren<Image>())
            if (img != fill) img.color = new Color(0.03f, 0.04f, 0.08f, 0.75f);

        Transform old = transform.Find("Nombre"); // Un refuerzo copiado de otro trae su etiqueta: se rehace
        if (old != null) DestroyImmediate(old.gameObject);
        var go = new GameObject("Nombre", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        var lr = (RectTransform)go.transform;
        lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one;
        lr.offsetMin = lr.offsetMax = Vector2.zero;
        label = go.AddComponent<TextMeshProUGUI>();
        label.enableAutoSizing = true;
        label.fontSizeMin = 28f;
        label.fontSizeMax = 50f;
        label.outlineWidth = 0.2f;
        label.outlineColor = Color.black;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.raycastTarget = false;

        Unit player = Unit.FindPlayer();
        bool enemy = unit != null && player != null && unit.IsEnemyOf(player);
        label.color = unit != null && unit == player ? new Color(1f, 0.86f, 0.3f) : enemy ? enemyColor : allyColor;
        Refresh();
    }

    void Refresh()
    {
        if (unit == null || label == null || shown == unit.displayName) return;
        shown = unit.displayName;
        label.text = $"<noparse>{shown}</noparse>";
    }

    void LateUpdate()
    {
        Refresh(); // En línea el nombre llega después (y cambia si un bot toma el puesto)
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        transform.rotation = cam.transform.rotation;

        // En la vista 2D la etiqueta va justo encima de la cabeza del sprite
        if (cam.orthographic && unit != null)
            transform.position = unit.transform.position + new Vector3(0f, 1.5f, 2.15f);
    }
}
