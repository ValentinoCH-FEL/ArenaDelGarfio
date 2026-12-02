using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Simulador de equilibrio: partidas solo entre bots, con el tiempo acelerado, para medir qué tan parejo es el juego.
// Solo se activa al abrir el juego compilado con:
//   ArenaDelGarfio.exe -batchmode -nographics -simular <escena> <personajeAzul> <personajeRojo> <nivelAzul> <nivelRojo> <segundos>
//   personajes: equilibrado | veloz | tanque · niveles: 1 a 6 · segundos: tiempo de juego simulado
// Escribe el resultado en el registro (Player.log) en líneas que empiezan con [SIM].
public class Simulador : MonoBehaviour
{
    string escena, personajeAzul, personajeRojo;
    int nivelAzul, nivelRojo;
    int nivelJugador;          // Nivel del que era el jugador (simula a una persona nueva); 0 = igual que su bando
    Unit exJugador;
    float segundos;
    readonly int[] kills = new int[2];
    readonly int[] muertes = new int[2];
    bool listo;
    float inicio;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Iniciar()
    {
        string[] a = System.Environment.GetCommandLineArgs();
        int i = System.Array.IndexOf(a, "-simular");
        if (i < 0 || i + 6 >= a.Length) return;

        var go = new GameObject("Simulador");
        DontDestroyOnLoad(go);
        var sim = go.AddComponent<Simulador>();
        sim.escena = a[i + 1];
        sim.personajeAzul = a[i + 2];
        sim.personajeRojo = a[i + 3];
        // "1+2" = el jugador juega como nivel 1 y su aliado como nivel 2
        string[] na = a[i + 4].Split('+');
        sim.nivelJugador = na.Length > 1 ? int.Parse(na[0]) : 0;
        sim.nivelAzul = int.Parse(na[na.Length - 1]);
        sim.nivelRojo = int.Parse(a[i + 5]);
        sim.segundos = float.Parse(a[i + 6], System.Globalization.CultureInfo.InvariantCulture);
    }

    IEnumerator Start()
    {
        Application.targetFrameRate = -1;
        Time.captureDeltaTime = 1f / 50f;   // Cada cuadro avanza 20 ms de juego, sin importar el tiempo real
        GameSession.Mode = GameMode.Clasico;
        GameSession.Character = 0;
        SceneManager.LoadScene(escena);
        yield return null;
        yield return null;

        var gm = GameManager.Instance;
        if (gm == null) { Debug.Log("[SIM] ERROR sin GameManager"); Application.Quit(1); yield break; }
        gm.killsToWinRound = 100000;          // Una sola ronda larga: se cuentan kills, no rondas
        gm.increasePerRound = false;
        gm.leadForExtraDifficulty = 100000;   // Sin ajuste automático de dificultad

        BotController modelo = null;
        foreach (var u in Unit.All) if (u != null && u.GetComponent<BotController>() != null) { modelo = u.GetComponent<BotController>(); break; }

        foreach (var u in Unit.All.ToArray())
        {
            if (u == null) continue;
            if (u.GetComponent<PlayerController>() != null) { ConvertirEnBot(u, modelo); exJugador = u; }
            string p = u.team == TeamId.Azul ? personajeAzul : personajeRojo;
            AplicarPersonaje(u, p);
            u.Health.OnDied += (h, killer) => Contar(u, killer);
        }
        inicio = Time.time;
        listo = true;
        Debug.Log($"[SIM] INICIO {escena} jugador=nv{nivelJugador} azul={personajeAzul}(nv{nivelAzul}) rojo={personajeRojo}(nv{nivelRojo}) {segundos}s");
    }

    // El jugador pasa a ser un bot más (lo contrario de lo que hace el modo 2 Jugadores)
    static void ConvertirEnBot(Unit u, BotController modelo)
    {
        var pc = u.GetComponent<PlayerController>();
        var cc = u.GetComponent<CharacterController>();
        if (pc != null) DestroyImmediate(pc);
        if (cc != null) DestroyImmediate(cc);
        var capsule = u.gameObject.AddComponent<CapsuleCollider>();
        capsule.height = 2f; capsule.radius = 0.5f;

        var bot = u.gameObject.AddComponent<BotController>();   // Agrega también el NavMeshAgent
        var agent = u.GetComponent<NavMeshAgent>();
        var m = modelo != null ? modelo.GetComponent<NavMeshAgent>() : null;
        if (m != null)
        {
            agent.radius = m.radius; agent.height = m.height; agent.baseOffset = m.baseOffset;
            agent.acceleration = m.acceleration; agent.angularSpeed = m.angularSpeed;
            agent.stoppingDistance = m.stoppingDistance; agent.obstacleAvoidanceType = m.obstacleAvoidanceType;
        }
        agent.Warp(u.transform.position);

        foreach (var ab in new MonoBehaviour[] { u.GetComponent<HookAbility>(), u.GetComponent<NetAbility>(), u.GetComponent<DashAbility>(), u.GetComponent<ShieldAbility>() })
        {
            if (ab == null) continue;
            var f = ab.GetType().GetField("usePlayerInput");
            if (f != null) f.SetValue(ab, false);
        }
        u.Status.Refresh();
    }

    static CharacterInfo Info(string nombre)
    {
        int k = System.Array.IndexOf(SpriteCharacter.Kinds, nombre);
        return GameSession.Characters[Mathf.Max(0, k)];
    }

    void AplicarPersonaje(Unit u, string nombre)
    {
        CharacterInfo info = Info(nombre);
        u.Health.AddMaxHealth(info.health - u.Health.Max);
        var hook = u.GetComponent<HookAbility>();
        if (hook != null) { hook.damage = info.hookDamage; hook.cooldown = info.hookCooldown; }
        var sc = u.GetComponent<SpriteCharacter>();
        if (sc != null) sc.SetKind(Mathf.Max(0, System.Array.IndexOf(SpriteCharacter.Kinds, nombre)));
    }

    // Mantiene el nivel y la velocidad de cada bando (el juego los cambia al reaparecer)
    void LateUpdate()
    {
        if (!listo) return;
        foreach (var u in Unit.All)
        {
            if (u == null) continue;
            var bot = u.GetComponent<BotController>();
            if (bot == null) continue;
            int nivel = u.team == TeamId.Azul ? nivelAzul : nivelRojo;
            if (u == exJugador && nivelJugador > 0) nivel = nivelJugador;
            if (bot.level != nivel) bot.ApplyDifficulty(nivel);
            CharacterInfo info = Info(u.team == TeamId.Azul ? personajeAzul : personajeRojo);
            bot.speedBonus = bot.moveSpeed * (info.speed / 6f - 1f);   // Veloz corre más, Orejón menos
        }

        if (Time.time - inicio >= segundos)
        {
            listo = false;
            float min = segundos / 60f;
            Debug.Log($"[SIM] RESULTADO {escena} jugador=nv{nivelJugador} azul={personajeAzul}(nv{nivelAzul}) rojo={personajeRojo}(nv{nivelRojo}) " +
                      $"killsAzul={kills[0]} killsRojo={kills[1]} killsPorMin={(kills[0] + kills[1]) / min:0.0} " +
                      $"proporcionAzul={(kills[0] + kills[1] > 0 ? (float)kills[0] / (kills[0] + kills[1]) : 0.5f):0.000}");
            Application.Quit(0);
        }
    }

    void Contar(Unit victima, GameObject asesino)
    {
        if (!listo) return;
        muertes[(int)victima.team]++;
        kills[victima.team == TeamId.Azul ? 1 : 0]++;   // Cada muerte es un punto para el otro bando
    }
}
