using UnityEngine;
using UnityEngine.InputSystem;

// Pantalla completa o modo ventana. El juego empieza en pantalla completa (salvo que el jugador
// haya elegido ventana con el botón del menú o con F11). F11 o Alt+Enter cambian en cualquier momento.
public class PantallaModo : MonoBehaviour
{
    const string Clave = "pantalla_ventana"; // 1 = ventana, 0 = pantalla completa
    public static event System.Action AlCambiar;

    public static bool Completa => Screen.fullScreenMode != FullScreenMode.Windowed;
    public static string Texto => Completa ? "Modo ventana" : "Pantalla completa";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Iniciar()
    {
        var go = new GameObject("PantallaModo");
        DontDestroyOnLoad(go);
        go.AddComponent<PantallaModo>();

#if !UNITY_WEBGL || UNITY_EDITOR
        // Si se abre con -screen-fullscreen (pruebas) se respeta; si no, se usa lo que eligió el jugador
        if (System.Environment.CommandLine.Contains("-screen-fullscreen")) return;
        if (PlayerPrefs.GetInt(Clave, 0) == 1) Ventana();
        else PonerCompleta();
#endif
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (k == null) return;
        bool alt = k.leftAltKey.isPressed || k.rightAltKey.isPressed;
        if (k.f11Key.wasPressedThisFrame || (alt && k.enterKey.wasPressedThisFrame)) Alternar();
    }

    public static void Alternar()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        Screen.fullScreen = !Screen.fullScreen; // El navegador lo aplica con el clic o la tecla
#else
        bool aVentana = Completa;
        if (aVentana) Ventana(); else PonerCompleta();
        PlayerPrefs.SetInt(Clave, aVentana ? 1 : 0);
        PlayerPrefs.Save();
#endif
        AlCambiar?.Invoke();
    }

    static void PonerCompleta()
    {
        Resolution r = Screen.currentResolution;
        Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
    }

    static void Ventana()
    {
        int w = Mathf.Min(1280, Screen.currentResolution.width - 80), h = w * 9 / 16;
        Screen.SetResolution(w, h, FullScreenMode.Windowed);
    }
}
