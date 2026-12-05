using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Reglas de la partida: cuenta regresiva, kills, rondas, respawn, oro, pausa y fin del juego.
// Modos: Batalla (tú y un aliado contra 2 bots), 2 Jugadores (uno en cada orilla, en la misma PC),
// En línea (de 2 a 4 personas; los puestos vacíos los ocupan bots) y Tutorial (ver Tutorial.cs).
public enum GameState { Cuenta, Jugando, FinRonda, FinPartida }

[DefaultExecutionOrder(-50)] // Prepara los equipos antes de que la interfaz busque al jugador
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Reglas")]
    public int killsToWinRound = 10;
    public int roundsToWin = 2;          // Mejor de 3
    public float respawnDelay = 4f;
    public int countdownSeconds = 3;
    public TeamId playerTeam = TeamId.Azul;

    [Header("Reaparición al azar (cada equipo en su lado del río)")]
    public bool randomRespawn = true;
    public float respawnHalfWidth = 16f;   // Qué tan a la izquierda o derecha (eje X)
    public float respawnMinDistance = 3f;  // Distancia mínima al río (eje Z)
    public float respawnMaxDistance = 11f; // Distancia máxima al río
    public bool showRespawnTimers = true;  // Mensajes de reaparición en pantalla

    [Header("Oro")]
    public int goldPerKill = 100;
    public int goldPerRound = 150;
    public float goldPerSecond = 5f;     // Oro que todos ganan cada segundo mientras se juega

    [Header("Dificultad de la IA (1 a 6)")]
    [Range(1, 6)] public int baseDifficulty = 2;   // Arena01: 2 · Arena02: 3 · Arena03: 4
    public bool increasePerRound = false;           // +1 por cada ronda nueva (apagado: el evento recibe a jugadores nuevos)
    public int leadForExtraDifficulty = 4;          // Si el jugador saca esta ventaja en kills, +1
    public List<ItemData> botItems = new List<ItemData>(); // Mejoras que los bots compran al final de cada ronda

    [Header("Efectos")]
    public GameObject deathEffectPrefab;

    public GameState State { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsPlaying => State == GameState.Jugando && !IsPaused;
    public int Round { get; private set; }

    public bool IsVersus => GameSession.Mode == GameMode.Versus;          // 2 jugadores en la misma PC
    public bool IsOnline => GameSession.Mode == GameMode.EnLinea;
    public bool IsTutorial => GameSession.Mode == GameMode.Tutorial;
    public bool AgainstHumans => IsVersus || IsOnline;                   // Sin ajuste de dificultad por ventaja

    public event Action OnScoreChanged;
    public event Action<int> OnCountdown;      // 3, 2, 1 y 0 (0 = ¡YA!)
    public event Action<int> OnRoundStarted;
    public event Action<TeamId> OnRoundEnded;  // equipo ganador
    public event Action<bool> OnGameOver;      // true = ganó el equipo del jugador
    public event Action<Unit, Unit> OnKill;    // asesino (puede ser null), víctima

    public event Action<int> OnDifficultyChanged;
    public event Action<string> OnAnnouncement;    // "Jugador: ¡DOBLE KILL!", "¡PRIMERA SANGRE!"...

    // Rachas de kills
    readonly Dictionary<Unit, int> killStreak = new Dictionary<Unit, int>();
    readonly Dictionary<Unit, int> multiKill = new Dictionary<Unit, int>();
    readonly Dictionary<Unit, float> lastKillTime = new Dictionary<Unit, float>();
    bool firstBlood;
    public float multiKillWindow = 8f;

    readonly int[] kills = new int[2];
    readonly int[] roundsWon = new int[2];
    readonly HashSet<Unit> registered = new HashSet<Unit>();
    int roundToken;
    int appliedDifficulty = -1;
    readonly Dictionary<Unit, float> respawnAt = new Dictionary<Unit, float>();
    float goldAccumulator;

    // El HUD lee esto para mostrar "Reapareces en X" (Time.time en que reaparece cada unidad)
    public IReadOnlyDictionary<Unit, float> RespawnTimes => respawnAt;

    void Update()
    {
        if (!IsPlaying) return;

        // Oro por segundo para todos (también para los bots, que lo gastan al final de la ronda)
        if (goldPerSecond <= 0f) return;
        goldAccumulator += goldPerSecond * Time.deltaTime;
        if (goldAccumulator < 1f) return;

        int gold = (int)goldAccumulator;
        goldAccumulator -= gold;
        foreach (var u in Unit.All)
            if (u != null && u.Wallet != null) u.Wallet.Add(gold);
    }

    public int GetKills(TeamId t) => kills[(int)t];
    public int GetRoundsWon(TeamId t) => roundsWon[(int)t];

    // Dificultad elegida en el menú principal (se guarda en PlayerPrefs)
    public const string DifficultyKey = "dificultad";
    public static readonly string[] DifficultyNames = { "Fácil", "Normal", "Difícil" };
    static readonly int[] DifficultyOffsets = { -2, 0, 2 };
    public static int MenuDifficulty => Mathf.Clamp(PlayerPrefs.GetInt(DifficultyKey, 1), 0, 2);

    // Dificultad actual de los bots
    public int Difficulty
    {
        get
        {
            if (IsTutorial) return 1;
            int d = baseDifficulty + DifficultyOffsets[MenuDifficulty] + (increasePerRound ? Mathf.Max(0, Round - 1) : 0);
            int playerLead = kills[(int)playerTeam] - kills[(int)Other(playerTeam)];
            if (playerLead >= leadForExtraDifficulty && !AgainstHumans) d++;
            return Mathf.Clamp(d, 1, 6);
        }
    }

    void Awake()
    {
        Instance = this;
        Time.timeScale = 1f;
        MatchStats.Reset();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (IsVersus) SetupSecondPlayer();
        if (IsOnline) PartidaEnLinea.PrepararUnidades(this); // Personas en sus puestos; los demás quedan como bots
        else ApplyCharacter(Unit.FindPlayer(), GameSession.Character);
        VozControl.Reiniciar();
        gameObject.AddComponent<ComandosVoz>(); // Tecla V: control por voz

        foreach (var u in Unit.All.ToArray()) Register(u);

        if (IsTutorial)
        {
            gameObject.AddComponent<Tutorial>();
            StartCoroutine(StartRoundRoutine());
        }
        // En línea la ronda empieza cuando todos cargaron la arena
        else if (IsOnline) gameObject.AddComponent<PartidaEnLinea>();
        else StartCoroutine(StartRoundRoutine());
    }

    public void ComenzarEnLinea() => StartCoroutine(StartRoundRoutine());

    // El invitado no calcula las reglas: copia lo que le manda el anfitrión
    public void ApplyRemote(int kills0, int kills1, int rounds0, int rounds1, int round, GameState state)
    {
        bool changed = kills[0] != kills0 || kills[1] != kills1 || roundsWon[0] != rounds0 || roundsWon[1] != rounds1 || Round != round;
        kills[0] = kills0;
        kills[1] = kills1;
        roundsWon[0] = rounds0;
        roundsWon[1] = rounds1;
        Round = round;
        State = state;
        if (changed) OnScoreChanged?.Invoke();
    }

    public void AvisarCuenta(int number) => OnCountdown?.Invoke(number);

    public void AvisarRonda(int round)
    {
        OnRoundStarted?.Invoke(round);
        AudioManager.Play(Sfx.InicioRonda);
    }

    public void AvisarFinRonda(TeamId winner) => OnRoundEnded?.Invoke(winner);

    public void AvisarFinPartida(TeamId winner)
    {
        State = GameState.FinPartida;
        bool won = winner == playerTeam;
        OnGameOver?.Invoke(won);
        AudioManager.Play(won ? Sfx.Victoria : Sfx.Derrota);
    }

    public void AvisarKill(Unit killer, Unit victim)
    {
        if (victim == null) return;
        OnKill?.Invoke(killer, victim);
        AudioManager.Play(Sfx.Muerte);
        CameraFollow.Shake(0.3f, 0.2f);
        Efectos.Eliminado(victim.transform.position, victim.team);
        if (deathEffectPrefab != null) Instantiate(deathEffectPrefab, victim.transform.position, Quaternion.identity);
    }

    public void Register(Unit unit)
    {
        if (unit == null || !registered.Add(unit)) return;
        unit.Health.OnDied += (h, killer) => HandleDeath(unit, killer);
    }

    // Modo 2 Jugadores: un bot rojo pasa a ser controlado por el segundo jugador
    void SetupSecondPlayer()
    {
        var candidates = Unit.All.FindAll(u => u != null && u.team != playerTeam && u.GetComponent<BotController>() != null);
        candidates.Sort((x, y) => x.SpawnPosition.x.CompareTo(y.SpawnPosition.x));
        if (candidates.Count == 0) return;
        ConvertToPlayer(candidates[0], 1);
        candidates[0].displayName = "Jugador 2";
    }

    // Un bot pasa a ser manejado por una persona (playerIndex 1 = jugador 2 en esta PC o el primer invitado en línea)
    public static void ConvertToPlayer(Unit u, int playerIndex)
    {
        BotController bot = u.GetComponent<BotController>();
        if (bot != null) DestroyImmediate(bot);
        NavMeshAgent agent = u.GetComponent<NavMeshAgent>();
        if (agent != null) DestroyImmediate(agent);
        CapsuleCollider capsule = u.GetComponent<CapsuleCollider>();
        if (capsule != null) DestroyImmediate(capsule);

        var cc = u.GetComponent<CharacterController>();
        if (cc == null)
        {
            cc = u.gameObject.AddComponent<CharacterController>();
            cc.center = Vector3.zero;
            cc.height = 2f;
            cc.radius = 0.5f;
        }
        var pc = u.GetComponent<PlayerController>();
        if (pc == null) pc = u.gameObject.AddComponent<PlayerController>();
        pc.playerIndex = playerIndex;
        SetPlayerInput(u, true);
        u.Status.Refresh();
    }

    // Una persona que se fue de la partida en línea: su personaje lo sigue manejando un bot
    public static BotController ConvertToBot(Unit u)
    {
        var pc = u.GetComponent<PlayerController>();
        var cc = u.GetComponent<CharacterController>();
        float speed = pc != null ? pc.moveSpeed : 6f;
        if (pc != null) DestroyImmediate(pc);
        if (cc != null) DestroyImmediate(cc);
        if (u.GetComponent<CapsuleCollider>() == null)
        {
            var capsule = u.gameObject.AddComponent<CapsuleCollider>();
            capsule.height = 2f;
            capsule.radius = 0.5f;
        }

        var bot = u.gameObject.AddComponent<BotController>();   // Agrega también el NavMeshAgent
        bot.characterSpeed = speed / 6f;
        var agent = u.GetComponent<NavMeshAgent>();
        agent.radius = 0.5f;
        agent.height = 2f;
        agent.baseOffset = 1f;
        agent.acceleration = 40f;
        agent.angularSpeed = 720f;
        agent.stoppingDistance = 0.2f;
        if (u.gameObject.activeInHierarchy) agent.Warp(u.transform.position);
        SetPlayerInput(u, false);
        u.isPlayer = false;
        u.Status.Refresh();
        if (Instance != null) bot.ApplyDifficulty(Instance.Difficulty);
        return bot;
    }

    static void SetPlayerInput(Unit u, bool on)
    {
        var hook = u.GetComponent<HookAbility>(); if (hook != null) hook.usePlayerInput = on;
        var net = u.GetComponent<NetAbility>(); if (net != null) net.usePlayerInput = on;
        var dash = u.GetComponent<DashAbility>(); if (dash != null) dash.usePlayerInput = on;
        var shield = u.GetComponent<ShieldAbility>(); if (shield != null) shield.usePlayerInput = on;
    }

    public void NotifyScoreChanged() => OnScoreChanged?.Invoke();

    // Aplica a una unidad el personaje elegido (velocidad, garfio y dibujo)
    public void ApplyCharacter(Unit player, int index)
    {
        index = Mathf.Clamp(index, 0, GameSession.Characters.Length - 1);
        CharacterInfo info = GameSession.Characters[index];
        if (player == null) return;

        var pc = player.GetComponent<PlayerController>();
        if (pc != null) pc.moveSpeed = info.speed;
        var bot = player.GetComponent<BotController>();
        if (bot != null) bot.characterSpeed = info.speed / 6f;
        ApplyHook(player, info);

        var sprite = player.GetComponent<SpriteCharacter>();
        if (sprite != null) sprite.SetKind(index);
        player.Status.Refresh();
    }

    public static void ApplyHook(Unit u, CharacterInfo info)
    {
        var hook = u.GetComponent<HookAbility>();
        if (hook == null) return;
        hook.cooldown = info.hookCooldown;
        hook.range = info.hookRange;
        hook.speed = info.hookSpeed;
    }

    IEnumerator StartRoundRoutine()
    {
        yield return null; // Esperar un frame para que la UI se suscriba a los eventos

        roundToken++;
        Round++;
        kills[0] = kills[1] = 0;

        StopEverything();
        killStreak.Clear();
        multiKill.Clear();
        lastKillTime.Clear();
        firstBlood = false;
        foreach (var u in Unit.All)
            if (u != null) u.ResetToSpawn();

        ApplyDifficulty();
        OnScoreChanged?.Invoke();
        State = GameState.Cuenta;

        for (int i = countdownSeconds; i > 0; i--)
        {
            OnCountdown?.Invoke(i);
            yield return new WaitForSeconds(1f);
        }

        OnCountdown?.Invoke(0);
        State = GameState.Jugando;
        OnRoundStarted?.Invoke(Round);
        AudioManager.Play(Sfx.InicioRonda);
    }

    void HandleDeath(Unit victim, GameObject killerObj)
    {
        Unit killer = killerObj != null ? killerObj.GetComponent<Unit>() : null;
        bool validKill = killer != null && killer.IsEnemyOf(victim);
        TeamId scoringTeam = validKill ? killer.team : Other(victim.team);

        if (State == GameState.Jugando)
        {
            kills[(int)scoringTeam]++;
            if (validKill && killer.Wallet != null)
            {
                killer.Wallet.Add(goldPerKill);
                if (killer.isPlayer) AudioManager.Play(Sfx.Moneda);
            }
            if (validKill) AnnounceKill(killer);
            if (validKill && killer.isPlayer) MatchStats.Kills++;
            if (victim.isPlayer) MatchStats.Deaths++;
        }
        killStreak[victim] = 0;
        if (victim.isPlayer) CameraFollow.Shake(0.5f, 0.3f);
        else if (killer != null && killer.isPlayer) CameraFollow.Shake(0.3f, 0.2f);

        ApplyDifficulty();
        OnKill?.Invoke(killer, victim);
        AudioManager.Play(Sfx.Muerte);
        Efectos.Eliminado(victim.transform.position, victim.team);
        if (deathEffectPrefab != null)
            Instantiate(deathEffectPrefab, victim.transform.position, Quaternion.identity);

        victim.gameObject.SetActive(false);

        OnScoreChanged?.Invoke();
        if (State == GameState.Jugando && kills[(int)scoringTeam] >= killsToWinRound)
        {
            EndRound(scoringTeam);
            return;
        }

        float delay = respawnDelay;
        respawnAt[victim] = Time.time + delay;
        StartCoroutine(RespawnRoutine(victim, roundToken, delay));
    }

    // ---------------------------------------------------------------------------------------------

    public void Announce(string message) => OnAnnouncement?.Invoke(message);

    void AnnounceKill(Unit killer)
    {
        int streak = (killStreak.TryGetValue(killer, out int s) ? s : 0) + 1;
        killStreak[killer] = streak;

        float last = lastKillTime.TryGetValue(killer, out float t) ? t : -999f;
        int multi = Time.time - last <= multiKillWindow ? (multiKill.TryGetValue(killer, out int m) ? m : 1) + 1 : 1;
        multiKill[killer] = multi;
        lastKillTime[killer] = Time.time;

        string message = null;
        if (!firstBlood) { firstBlood = true; message = "¡PRIMERA SANGRE!"; }
        if (multi == 2) message = "¡DOBLE KILL!";
        else if (multi == 3) message = "¡TRIPLE KILL!";
        else if (multi >= 4) message = "¡MASACRE!";
        else if (streak == 3) message = "¡EN RACHA!";
        else if (streak == 5) message = "¡IMPARABLE!";
        else if (streak == 7) message = "¡LEYENDA!";

        if (message != null) OnAnnouncement?.Invoke($"{killer.displayName}\n{message}");
    }

    IEnumerator RespawnRoutine(Unit unit, int token, float delay)
    {
        yield return new WaitForSeconds(delay);
        respawnAt.Remove(unit);
        if (unit == null || token != roundToken || State == GameState.FinPartida) yield break;

        if (randomRespawn) unit.Revive(RandomRespawnPoint(unit, out Quaternion rot), rot);
        else unit.ResetToSpawn();
    }

    // Punto al azar del lado del río de esa unidad, mirando hacia el río
    Vector3 RandomRespawnPoint(Unit unit, out Quaternion rotation)
    {
        float side = unit.SpawnPosition.z >= 0f ? 1f : -1f;
        rotation = Quaternion.LookRotation(new Vector3(0f, 0f, -side));

        for (int i = 0; i < 20; i++)
        {
            Vector3 p = new Vector3(
                UnityEngine.Random.Range(-respawnHalfWidth, respawnHalfWidth),
                unit.SpawnPosition.y,
                side * UnityEngine.Random.Range(respawnMinDistance, respawnMaxDistance));

            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && hit.position.z * side > 0f)
                return new Vector3(hit.position.x, unit.SpawnPosition.y, hit.position.z);
        }
        return unit.SpawnPosition;
    }

    // Al terminar una ronda o la partida se limpia todo: garfios, redes y runas en el aire
    void StopEverything()
    {
        foreach (var h in HookProjectile.Active.ToArray())
            if (h != null) Destroy(h.gameObject);
        foreach (var n in NetProjectile.Active.ToArray())
            if (n != null) Destroy(n.gameObject);
        foreach (var r in Rune.Active.ToArray())
            if (r != null) Destroy(r.gameObject);

        foreach (var u in Unit.All)
            if (u != null && u.IsAlive) u.Status.ClearAll();

        roundToken++;        // Cancela las reapariciones pendientes
        respawnAt.Clear();
    }

    void EndRound(TeamId winner)
    {
        State = GameState.FinRonda;
        StopEverything();
        roundsWon[(int)winner]++;

        foreach (var u in Unit.All)
        {
            if (u == null || u.Wallet == null) continue;
            u.Wallet.Add(goldPerRound);
            BotController bot = u.GetComponent<BotController>();
            if (bot != null && !AgainstHumans && u.team != playerTeam) bot.BuyUpgrades(botItems);
        }

        OnRoundEnded?.Invoke(winner);
        OnScoreChanged?.Invoke();

        if (roundsWon[(int)winner] >= roundsToWin)
        {
            State = GameState.FinPartida;
            bool playerWon = winner == playerTeam;
            if (playerWon && GameSession.Mode == GameMode.Clasico) Niveles.CompletarActual();
            OnGameOver?.Invoke(playerWon);
            AudioManager.Play(playerWon || IsVersus ? Sfx.Victoria : Sfx.Derrota);
        }
        else
        {
            StartCoroutine(NextRoundRoutine());
        }
    }

    IEnumerator NextRoundRoutine()
    {
        yield return new WaitForSeconds(3f);
        yield return StartCoroutine(StartRoundRoutine());
    }

    // Todos los bots usan la misma dificultad: el aliado ayuda tanto como pelean los enemigos
    void ApplyDifficulty()
    {
        int d = Difficulty;
        if (d == appliedDifficulty) return;
        appliedDifficulty = d;

        foreach (var u in Unit.All)
        {
            if (u == null) continue;
            BotController bot = u.GetComponent<BotController>();
            if (bot == null) continue;
            bot.ApplyDifficulty(d);
        }

        OnDifficultyChanged?.Invoke(d);
    }

    public void SetPaused(bool paused)
    {
        if (IsOnline) return; // En línea no se puede congelar la partida de los demás
        IsPaused = paused;
        Time.timeScale = paused ? 0f : 1f;
    }

    public static TeamId Other(TeamId t) => t == TeamId.Azul ? TeamId.Rojo : TeamId.Azul;
}
