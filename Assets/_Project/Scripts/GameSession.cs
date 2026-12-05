using UnityEngine;
using UnityEngine.InputSystem;

// Lo que el jugador elige en el menú (modo, personaje) y los controles de cada jugador.
// Historia: capítulos de la guerra civil inca en orden. Oleadas: aguantar enemigos cada vez más fuertes.
// Memoria: repetir secuencias de runas con el garfio. (El 2 era el modo 2 Jugadores, que se quitó.)
public enum GameMode { Historia = 0, Oleadas = 1, Memoria = 3, Tutorial = 4, EnLinea = 5 }

public class CharacterInfo
{
    public string name, description, model;
    public float speed, hookCooldown, hookRange, hookSpeed;   // Todos mueren de un garfiazo: cambian en lo demás
}

public static class GameSession
{
    public const string ModeKey = "modo";
    public const string CharacterKey = "personaje";

    public static string ModeName(GameMode m) => m switch
    {
        GameMode.Oleadas => "Oleadas",
        GameMode.Memoria => "Memoria",
        GameMode.Tutorial => "Tutorial",
        GameMode.EnLinea => "En línea",
        _ => "Historia",
    };

    public static readonly CharacterInfo[] Characters =
    {
        new CharacterInfo { name = "Guerrero", model = null, speed = 6f, hookCooldown = 3f, hookRange = 15f, hookSpeed = 16f,
            description = "Soldado del Cusco: equilibrado, sin puntos débiles." },
        new CharacterInfo { name = "Chasqui", model = "Modelo_Veloz", speed = 7f, hookCooldown = 3.3f, hookRange = 13.5f, hookSpeed = 16f,
            description = "Mensajero del Inca: el más rápido para esquivar, pero su cadena es corta." },
        new CharacterInfo { name = "Orejón", model = "Modelo_Tanque", speed = 5.4f, hookCooldown = 3.2f, hookRange = 17f, hookSpeed = 18f,
            description = "Noble guerrero: garfio largo y veloz, pero camina lento." },
    };

    public static GameMode Mode
    {
        // En línea no se guarda: depende de si hay una sala abierta
        get
        {
            if (PartidaEnLinea.Activa) return GameMode.EnLinea;
            int m = PlayerPrefs.GetInt(ModeKey, 0);
            return m == (int)GameMode.Oleadas || m == (int)GameMode.Memoria || m == (int)GameMode.Tutorial ? (GameMode)m : GameMode.Historia;
        }
        set { PlayerPrefs.SetInt(ModeKey, (int)value); PlayerPrefs.Save(); }
    }

    public static int Character
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(CharacterKey, 0), 0, Characters.Length - 1);
        set { PlayerPrefs.SetInt(CharacterKey, value); PlayerPrefs.Save(); }
    }

    public static CharacterInfo CurrentCharacter => Characters[Character];
}

// Estadísticas del jugador 1 durante la partida (se muestran al final).
public static class MatchStats
{
    public static int Kills, Deaths, HooksFired, HooksHit, Reflects, Runes;

    public static int Accuracy => HooksFired == 0 ? 0 : Mathf.RoundToInt(100f * HooksHit / HooksFired);

    public static int MemoryHits, MemoryErrors, MemorySpan; // Modo Memoria
    public static int MemoryAccuracy => MemoryHits + MemoryErrors == 0 ? 0 : Mathf.RoundToInt(100f * MemoryHits / (MemoryHits + MemoryErrors));

    public static void Reset() { Kills = Deaths = HooksFired = HooksHit = Reflects = Runes = MemoryHits = MemoryErrors = MemorySpan = 0; }
}

// Controles. Jugador 1: WASD + mouse. Jugador 2: flechas y las teclas punto, coma, guion y M, o un mando.
// En línea, el anfitrión usa playerIndex 1, 2 y 3 para las personas conectadas (sus controles llegan por la red).
public static class InputMap
{
    static Gamepad Pad(int player) => player == 1 ? Gamepad.current : null;

    static bool IsRemote(int player) => player >= 1 && PartidaEnLinea.EsAnfitrion;
    static ControlesRed R(int player) => PartidaEnLinea.RemotoDe(player);

    public static Vector2 Move(int player)
    {
        if (IsRemote(player)) return Vector2.ClampMagnitude(R(player).mover, 1f);
        Vector2 v = Vector2.zero;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (player == 0)
            {
                if (kb.wKey.isPressed) v.y += 1;
                if (kb.sKey.isPressed) v.y -= 1;
                if (kb.dKey.isPressed) v.x += 1;
                if (kb.aKey.isPressed) v.x -= 1;
            }
            else
            {
                if (kb.upArrowKey.isPressed) v.y += 1;
                if (kb.downArrowKey.isPressed) v.y -= 1;
                if (kb.rightArrowKey.isPressed) v.x += 1;
                if (kb.leftArrowKey.isPressed) v.x -= 1;
            }
        }
        var pad = Pad(player);
        if (pad != null && pad.leftStick.ReadValue().magnitude > 0.25f) v = pad.leftStick.ReadValue();
        if (player == 0 && v == Vector2.zero) v = VozControl.Direccion; // El teclado manda sobre la voz
        return Vector2.ClampMagnitude(v, 1f);
    }

    // Solo el mando: palanca derecha para apuntar
    public static Vector2 AimStick(int player)
    {
        var pad = Pad(player);
        return pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
    }

    public static bool Hook(int player)
    {
        if (IsRemote(player)) return R(player).garfio;
        var kb = Keyboard.current; var pad = Pad(player);
        if (player == 0)
            return VozControl.Pulsado(VozControl.Boton.Garfio) || (kb != null && kb.qKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame);
        return (kb != null && kb.periodKey.wasPressedThisFrame) || (pad != null && pad.rightTrigger.wasPressedThisFrame);
    }

    public static bool Net(int player)
    {
        if (IsRemote(player)) return R(player).red;
        var kb = Keyboard.current; var pad = Pad(player);
        if (player == 0)
            return VozControl.Pulsado(VozControl.Boton.Red) || (kb != null && kb.eKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame);
        return (kb != null && kb.commaKey.wasPressedThisFrame) || (pad != null && pad.leftTrigger.wasPressedThisFrame);
    }

    public static bool Phase(int player)
    {
        if (IsRemote(player)) return R(player).fase;
        var kb = Keyboard.current; var pad = Pad(player);
        if (player == 0) return VozControl.Pulsado(VozControl.Boton.Fase) || (kb != null && kb.spaceKey.wasPressedThisFrame);
        return (kb != null && kb.slashKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame);
    }

    public static bool Shield(int player)
    {
        if (IsRemote(player)) return R(player).escudo;
        var kb = Keyboard.current; var pad = Pad(player);
        if (player == 0) return VozControl.Pulsado(VozControl.Boton.Escudo) || (kb != null && kb.fKey.wasPressedThisFrame);
        return (kb != null && kb.mKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
    }
}
