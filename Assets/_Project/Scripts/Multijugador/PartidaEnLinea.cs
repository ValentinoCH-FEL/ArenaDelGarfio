using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

// Partida en línea de 2 a 4 personas (2 contra 2; los puestos vacíos los ocupan bots).
//  - El ANFITRIÓN simula todo: movimiento, garfios, muertes y marcador.
//  - Cada INVITADO solo envía sus controles y dibuja lo que el anfitrión le manda.
// Así todos ven siempre el mismo marcador.
//
// Puestos: 0 y 2 = Cusco · 1 y 3 = Quito. Cada persona (también el anfitrión) elige su puesto en la sala
// haciendo clic en uno libre; los que quedan vacíos los ocupa un bot.
[DefaultExecutionOrder(100)]
public class PartidaEnLinea : MonoBehaviour
{
    const float SendInterval = 1f / 30f;
    public const int Puestos = RedNetcode.MaxJugadores;
    static readonly int[] OrdenDeLlegada = { 1, 2, 3, 0 };   // Al entrar se ocupa el primer puesto libre (luego se puede cambiar)

    public static bool Activa { get; private set; }
    public static bool EsAnfitrion => Activa && ServicioRed.Netcode.SoyAnfitrion;
    public static bool EsInvitado => Activa && !ServicioRed.Netcode.SoyAnfitrion;

    // Sala: nombre de quien ocupa cada puesto ("" = bot). El anfitrión la manda a todos.
    public static readonly List<string> Nombres = new List<string> { "", "", "", "" };
    public static int MiPuesto { get; private set; }
    static bool puestoAsignado;
    public static int PuestoAnfitrion { get; private set; }   // Dónde se sentó el anfitrión (para marcarlo en la sala)
    public static event Action AlCambiarSala;
    public static event Action<string> AlRechazar;
    public static int Personas => Nombres.Count(n => !string.IsNullOrEmpty(n));

    public static TeamId EquipoDe(int puesto) => puesto % 2 == 0 ? TeamId.Azul : TeamId.Rojo;

    // Controles de cada invitado, que el anfitrión aplica a su personaje.
    // playerIndex 0 es siempre el anfitrión; los invitados usan el número de su puesto, y el que se sienta en
    // el puesto 0 usa el número del puesto que dejó libre el anfitrión.
    static readonly ControlesRed[] remotos = { new ControlesRed(), new ControlesRed(), new ControlesRed(), new ControlesRed() };
    public static ControlesRed RemotoDe(int indice) => remotos[PuestoDeIndice(indice)];
    static int IndiceDePuesto(int puesto) => puesto == 0 ? MiPuesto : puesto;
    static int PuestoDeIndice(int indice) => Mathf.Clamp(indice == MiPuesto ? 0 : indice, 0, Puestos - 1);

    // La prueba automática pone aquí controles fingidos
    public static ControlesRed ControlesDePrueba;

    static readonly Dictionary<ulong, int> puestoDe = new Dictionary<ulong, int>();  // Anfitrión: invitado -> puesto
    static readonly Dictionary<int, int> listos = new Dictionary<int, int>();        // Puesto -> personaje
    static readonly Unit[] unidadDe = new Unit[Puestos];
    static bool suscrito;
    static PartidaEnLinea actual;

    GameManager gm;
    List<Unit> units;
    float nextSend, esperaHasta;
    bool started;
    readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();

    static string MiNombre
    {
        get
        {
            string n = PerfilJugador.Nombre;
            n = string.IsNullOrWhiteSpace(n) ? "Jugador" : n.Trim();
            return n.Length > 14 ? n.Substring(0, 14) : n;
        }
    }

    // -----------------------------------------------------------------------------------------
    // Sala: entrar, salir, empezar
    // -----------------------------------------------------------------------------------------

    // Se llama al abrir la pantalla de salas
    public static void Suscribir()
    {
        for (int i = 0; i < Puestos; i++) Nombres[i] = "";
        puestoDe.Clear();
        MiPuesto = 0;
        puestoAsignado = false;
        if (suscrito) return;
        suscrito = true;
        RedNetcode red = ServicioRed.Netcode;
        red.AlRecibir += RecibirDeSala;
        red.AlDesconectarse += Desconectado;
        red.AlCrearSala += _ => { Vaciar(); MiPuesto = PuestoAnfitrion = 0; puestoAsignado = true; Nombres[0] = MiNombre; AlCambiarSala?.Invoke(); };
        red.AlEntrarInvitado += EntroInvitado;
        red.AlSalirInvitado += SalioInvitado;
        red.AlConectarseOtroJugador += () =>
        {
            if (!red.SoyAnfitrion) red.Enviar(new MensajeRed { tipo = "hola", texto = MiNombre });
        };
    }

    static void Vaciar()
    {
        for (int i = 0; i < Puestos; i++) Nombres[i] = "";
        puestoDe.Clear();
    }

    static void EntroInvitado(ulong id)
    {
        RedNetcode red = ServicioRed.Netcode;
        if (string.IsNullOrEmpty(Nombres[MiPuesto])) Nombres[MiPuesto] = MiNombre; // El puesto del anfitrión nunca queda libre
        int libre = OrdenDeLlegada.Where(p => string.IsNullOrEmpty(Nombres[p])).DefaultIfEmpty(-1).First();
        if (Activa || libre < 0)
        {
            red.EnviarA(id, new MensajeRed { tipo = "rechazo", texto = Activa ? "La partida ya empezó" : "La sala está llena (4 jugadores)" });
            return;
        }
        puestoDe[id] = libre;
        Nombres[libre] = "Jugador " + (libre + 1);
        red.EnviarA(id, new MensajeRed { tipo = "puesto", a = libre });
        EnviarSala();
    }

    static void SalioInvitado(ulong id)
    {
        if (!puestoDe.TryGetValue(id, out int puesto)) return;
        puestoDe.Remove(id);
        string nombre = Nombres[puesto];
        Nombres[puesto] = "";
        remotos[puesto] = new ControlesRed();
        listos.Remove(puesto);
        EnviarSala();

        // En plena partida su personaje lo sigue manejando un bot
        Unit u = unidadDe[puesto];
        if (Activa && actual != null && u != null && u.GetComponent<PlayerController>() != null)
        {
            GameManager.ConvertToBot(u);
            u.displayName = nombre + " (bot)";
            if (GameManager.Instance != null) GameManager.Instance.Announce($"{nombre} se desconectó\nlo reemplaza un bot");
        }
    }

    // Clic en un puesto de la sala: el anfitrión se mueve solo; el invitado se lo pide al anfitrión
    public static void ElegirPuesto(int puesto)
    {
        RedNetcode red = ServicioRed.Netcode;
        if (Activa || puesto < 0 || puesto >= Puestos || !string.IsNullOrEmpty(Nombres[puesto])) return;
        if (red.SoyAnfitrion)
        {
            Nombres[puesto] = string.IsNullOrEmpty(Nombres[MiPuesto]) ? MiNombre : Nombres[MiPuesto];
            if (puesto != MiPuesto) Nombres[MiPuesto] = "";
            MiPuesto = puesto;
            EnviarSala();
        }
        else if (red.Conectado) red.Enviar(new MensajeRed { tipo = "cambiar", a = puesto });
    }

    static void EnviarSala()
    {
        PuestoAnfitrion = MiPuesto;
        ServicioRed.Netcode.Enviar(new MensajeRed { tipo = "sala", a = MiPuesto, nombres = new List<string>(Nombres) });
        AlCambiarSala?.Invoke();
    }

    // El anfitrión elige el nivel y todos cargan la misma arena
    public static void Empezar(string scene)
    {
        if (string.IsNullOrEmpty(Nombres[MiPuesto])) Nombres[MiPuesto] = MiNombre;
        ServicioRed.Netcode.Enviar(new MensajeRed { tipo = "cargar", texto = scene, a = GameManager.MenuDifficulty, nombres = new List<string>(Nombres) });
        Cargar(scene);
    }

    static void Cargar(string scene)
    {
        Activa = true;
        listos.Clear();
        for (int i = 0; i < Puestos; i++) remotos[i] = new ControlesRed();
        SceneLoader.Load(scene);
    }

    public static void Terminar()
    {
        Activa = false;
        ServicioRed.Actual.Salir();
    }

    static void RecibirDeSala(MensajeRed m)
    {
        RedNetcode red = ServicioRed.Netcode;
        if (red.SoyAnfitrion)
        {
            if (m.tipo == "hola" && puestoDe.TryGetValue(m.de, out int p) && !string.IsNullOrWhiteSpace(m.texto))
            {
                string n = m.texto.Trim();
                Nombres[p] = n.Length > 14 ? n.Substring(0, 14) : n;
                red.EnviarA(m.de, new MensajeRed { tipo = "puesto", a = p }); // Por si el primer aviso llegó antes de que escuchara
                EnviarSala();
            }
            else if (m.tipo == "listo" && puestoDe.TryGetValue(m.de, out int q)) listos[q] = Mathf.Clamp(m.a, 0, GameSession.Characters.Length - 1);
            else if (m.tipo == "cambiar" && !Activa && puestoDe.TryGetValue(m.de, out int desde)
                     && m.a >= 0 && m.a < Puestos && string.IsNullOrEmpty(Nombres[m.a]))
            {
                Nombres[m.a] = Nombres[desde];
                Nombres[desde] = "";
                puestoDe[m.de] = m.a;
                red.EnviarA(m.de, new MensajeRed { tipo = "puesto", a = m.a });
                EnviarSala();
            }
            return;
        }

        switch (m.tipo)
        {
            case "puesto": MiPuesto = Mathf.Clamp(m.a, 0, Puestos - 1); puestoAsignado = true; AlCambiarSala?.Invoke(); break;
            case "sala": CopiarNombres(m.nombres); PuestoAnfitrion = m.a; AlCambiarSala?.Invoke(); break;
            case "rechazo":
                red.Salir();
                AlRechazar?.Invoke(m.texto);
                break;
            case "cargar":
                if (!puestoAsignado || Array.IndexOf(Niveles.Escenas, m.texto) < 0) break;
                CopiarNombres(m.nombres);
                PlayerPrefs.SetInt(GameManager.DifficultyKey, m.a);
                Cargar(m.texto);
                break;
        }
    }

    static void CopiarNombres(List<string> list)
    {
        if (list == null) return;
        for (int i = 0; i < Puestos; i++) Nombres[i] = i < list.Count && list[i] != null ? list[i] : "";
    }

    static void Desconectado()
    {
        Debug.Log("[RED] se perdió la conexión (en partida: " + Activa + ")");
        Vaciar();
        AlCambiarSala?.Invoke();
        if (!Activa) return;
        Activa = false;
        ServicioRed.Actual.Salir();
        SceneLoader.Load("MainMenu");
    }

    // -----------------------------------------------------------------------------------------
    // Preparación de la arena (la llama el GameManager antes de que la interfaz busque al jugador)
    // -----------------------------------------------------------------------------------------

    public static void PrepararUnidades(GameManager gm)
    {
        Unit primero = Unit.All.FirstOrDefault(u => u != null && u.team == TeamId.Azul && u.isPlayer);
        Unit aliado = Unit.All.FirstOrDefault(u => u != null && u.team == TeamId.Azul && u != primero);
        List<Unit> rojos = Unit.All.Where(u => u != null && u.team == TeamId.Rojo).OrderBy(u => u.SpawnPosition.x).ToList();
        unidadDe[0] = primero;
        unidadDe[1] = rojos.Count > 0 ? rojos[0] : null;
        unidadDe[2] = aliado;
        unidadDe[3] = rojos.Count > 1 ? rojos[1] : null;

        bool anfitrion = ServicioRed.Netcode.SoyAnfitrion;
        Unit mio = unidadDe[Mathf.Clamp(MiPuesto, 0, Puestos - 1)];
        for (int p = 0; p < Puestos; p++)
        {
            Unit u = unidadDe[p];
            if (u == null) continue;
            bool persona = !string.IsNullOrEmpty(Nombres[p]);
            u.displayName = persona ? Nombres[p] : u.displayName + " (bot)";
            if (!anfitrion) continue;

            // En el anfitrión: su puesto lo maneja él (playerIndex 0), los de los invitados llegan por la red
            // y los vacíos son bots (el personaje que trae la escena como jugador pasa a bot si nadie lo eligió)
            if (u == mio) GameManager.ConvertToPlayer(u, 0);
            else if (persona) GameManager.ConvertToPlayer(u, IndiceDePuesto(p));
            else if (u.GetComponent<PlayerController>() != null) GameManager.ConvertToBot(u);
        }

        // Cada PC sigue a su propio personaje (la cámara y la interfaz)
        foreach (Unit u in Unit.All)
            if (u != null) u.isPlayer = u == mio;
        if (mio != null) gm.playerTeam = mio.team;
        if (anfitrion && mio != null) gm.ApplyCharacter(mio, GameSession.Character);
    }

    void Start()
    {
        actual = this;
        gm = GameManager.Instance;
        units = Unit.All.Where(u => u != null)
            .OrderBy(u => (int)u.team).ThenBy(u => u.SpawnPosition.x).ThenBy(u => u.SpawnPosition.z).ToList();

        RuneSpawner spawner = FindAnyObjectByType<RuneSpawner>();
        if (spawner != null) spawner.enabled = false;

        ServicioRed.Netcode.AlRecibir += Recibir;
        esperaHasta = Time.unscaledTime + 15f; // Si alguien no termina de cargar, se empieza igual

        if (EsInvitado) PrepararInvitado();
        else
        {
            gm.OnCountdown += c => Enviar("cuenta", a: c);
            gm.OnRoundStarted += r => Enviar("ronda", a: r);
            gm.OnRoundEnded += t => Enviar("finRonda", a: (int)t);
            gm.OnGameOver += won => Enviar("fin", a: (int)(won ? gm.playerTeam : GameManager.Other(gm.playerTeam)));
            gm.OnAnnouncement += text => Enviar("anuncio", text);
            gm.OnKill += (killer, victim) => Enviar("kill", a: units.IndexOf(killer), b: units.IndexOf(victim));
            Efectos.AlSacarChispas += EnviarChispas;
        }
    }

    // El invitado no simula nada: se apagan movimiento, IA y habilidades de todos
    void PrepararInvitado()
    {
        foreach (Unit u in units)
        {
            var bot = u.GetComponent<BotController>();
            if (bot != null) bot.enabled = false;
            var agent = u.GetComponent<NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            var cc = u.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            var pc = u.GetComponent<PlayerController>();
            if (pc != null) pc.enabled = false;

            var hook = u.GetComponent<HookAbility>(); if (hook != null) hook.usePlayerInput = false;
            var net = u.GetComponent<NetAbility>(); if (net != null) net.usePlayerInput = false;
            var dash = u.GetComponent<DashAbility>(); if (dash != null) dash.usePlayerInput = false;
            var shield = u.GetComponent<ShieldAbility>(); if (shield != null) shield.usePlayerInput = false;
        }
    }

    void OnDestroy()
    {
        if (actual == this) actual = null;
        ServicioRed.Netcode.AlRecibir -= Recibir;
        Efectos.AlSacarChispas -= EnviarChispas;
    }

    // -----------------------------------------------------------------------------------------
    // Cada cuadro
    // -----------------------------------------------------------------------------------------

    void Update()
    {
        if (!Activa) return;

        if (EsInvitado)
        {
            if (!started && Time.unscaledTime >= nextSend)
            {
                // Avisa hasta que lleguen los primeros datos del anfitrión
                nextSend = Time.unscaledTime + 0.3f;
                Enviar("listo", a: GameSession.Character, b: MiPuesto);
            }
            EnviarControles();
        }
        else if (!started && (TodosListos() || Time.unscaledTime > esperaHasta))
        {
            started = true;
            foreach (var pair in listos)
                if (unidadDe[pair.Key] != null) gm.ApplyCharacter(unidadDe[pair.Key], pair.Value);
            gm.ComenzarEnLinea();
        }
    }

    static bool TodosListos()
    {
        foreach (int p in puestoDe.Values)
            if (!listos.ContainsKey(p)) return false;
        return true;
    }

    // El anfitrión manda la foto de la partida después de que todo se movió
    void LateUpdate()
    {
        if (!EsAnfitrion) return;

        // Los botones pulsados ya se usaron en este cuadro
        foreach (var r in remotos) r.garfio = r.red = r.fase = r.escudo = false;

        if (!started || Time.unscaledTime < nextSend) return;
        nextSend = Time.unscaledTime + SendInterval;
        ServicioRed.Netcode.Enviar(new MensajeRed { tipo = "estado", estado = Fotografiar() });
    }

    void EnviarControles()
    {
        var c = new ControlesRed();
        Unit me = Unit.FindPlayer();
        if (ControlesDePrueba != null) c = ControlesDePrueba;
        else if (me != null)
        {
            c.mover = InputMap.Move(0);
            c.garfio = InputMap.Hook(0);
            c.red = InputMap.Net(0);
            c.fase = InputMap.Phase(0);
            c.escudo = InputMap.Shield(0);
            c.apuntar = me.transform.position + me.transform.forward * 12f;

            Camera cam = Camera.main;
            if (cam != null && Mouse.current != null)
            {
                Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
                if (new Plane(Vector3.up, me.transform.position).Raycast(ray, out float d)) c.apuntar = ray.GetPoint(d);
            }
            if (VozControl.Mira.HasValue) c.apuntar = VozControl.Mira.Value;
        }
        ServicioRed.Netcode.Enviar(new MensajeRed { tipo = "controles", controles = c });
    }

    EstadoRed Fotografiar()
    {
        var s = new EstadoRed
        {
            kills0 = gm.GetKills(TeamId.Azul), kills1 = gm.GetKills(TeamId.Rojo),
            rondas0 = gm.GetRoundsWon(TeamId.Azul), rondas1 = gm.GetRoundsWon(TeamId.Rojo),
            ronda = gm.Round, fase = (int)gm.State,
        };

        foreach (Unit u in units)
        {
            var state = new UnidadRed();
            s.unidades.Add(state);
            if (u == null) continue;

            var hook = u.GetComponent<HookAbility>();
            var net = u.GetComponent<NetAbility>();
            var dash = u.GetComponent<DashAbility>();
            var shield = u.GetComponent<ShieldAbility>();
            var sprite = u.GetComponent<SpriteCharacter>();

            state.p = u.transform.position;
            state.giro = u.transform.eulerAngles.y;
            state.viva = u.gameObject.activeSelf;
            state.enRed = u.Status.IsRooted;
            state.enFase = u.Status.IsPhased;
            state.jalado = u.Status.IsPulled;
            state.veloz = u.Status.HasHaste;
            state.furia = u.Status.HasFury;
            state.escudo = shield != null && shield.IsActive;
            state.dibujo = sprite != null ? sprite.Kind : 0;
            state.oro = u.Wallet != null ? u.Wallet.Gold : 0;
            state.recargaGarfio = hook != null ? hook.CooldownPercent : 0f;
            state.recargaRed = net != null ? net.CooldownPercent : 0f;
            state.recargaFase = dash != null ? dash.CooldownPercent : 0f;
            state.esperaEscudo = shield != null ? shield.SecondsLeft : 0f;
        }

        foreach (var h in HookProjectile.Active)
            if (h != null && h.Ability != null)
                s.proyectiles.Add(new ProyectilRed { id = h.gameObject.GetEntityId().GetHashCode(), dueno = units.IndexOf(h.Ability.Owner), p = h.transform.position });
        foreach (var n in NetProjectile.Active)
            if (n != null && n.Owner != null)
                s.proyectiles.Add(new ProyectilRed { id = n.gameObject.GetEntityId().GetHashCode(), dueno = units.IndexOf(n.Owner), p = n.transform.position, esRed = true });
        return s;
    }

    // -----------------------------------------------------------------------------------------
    // Mensajes de la partida
    // -----------------------------------------------------------------------------------------

    static void Enviar(string type, string text = null, int a = 0, int b = 0) =>
        ServicioRed.Netcode.Enviar(new MensajeRed { tipo = type, texto = text, a = a, b = b });

    void EnviarChispas(Vector3 p) => ServicioRed.Netcode.Enviar(new MensajeRed { tipo = "chispas", punto = p });

    void Recibir(MensajeRed m)
    {
        if (EsAnfitrion)
        {
            if (m.tipo != "controles" || m.controles == null || !puestoDe.TryGetValue(m.de, out int puesto)) return;
            // Los botones se acumulan hasta que el juego los lea
            ControlesRed c = m.controles, before = remotos[puesto];
            c.garfio |= before.garfio;
            c.red |= before.red;
            c.fase |= before.fase;
            c.escudo |= before.escudo;
            remotos[puesto] = c;
            return;
        }

        switch (m.tipo)
        {
            case "estado": started = true; Aplicar(m.estado); break;
            case "cuenta": gm.AvisarCuenta(m.a); break;
            case "ronda": gm.AvisarRonda(m.a); break;
            case "finRonda": gm.AvisarFinRonda((TeamId)m.a); break;
            case "fin": gm.AvisarFinPartida((TeamId)m.a); break;
            case "anuncio": gm.Announce(m.texto); break;
            case "kill": gm.AvisarKill(At(m.a), At(m.b)); break;
            case "chispas": Efectos.Chispas(m.punto); AudioManager.Play(Sfx.GarfioPared); break;
        }
    }

    Unit At(int i) => i >= 0 && i < units.Count ? units[i] : null;

    void Aplicar(EstadoRed s)
    {
        for (int i = 0; i < units.Count && i < s.unidades.Count; i++)
        {
            Unit u = units[i];
            UnidadRed state = s.unidades[i];
            if (u == null) continue;

            if (state.viva && !u.gameObject.activeSelf)
            {
                u.gameObject.SetActive(true);
                u.transform.position = state.p;
                u.Health.ResetHealth();
            }

            var sprite = u.GetComponent<SpriteCharacter>();
            if (sprite != null && sprite.Kind != state.dibujo) sprite.SetKind(state.dibujo);
            if (!state.viva) { u.gameObject.SetActive(false); continue; }

            // Interpolación suave hacia la posición del anfitrión
            bool far = (u.transform.position - state.p).sqrMagnitude > 16f;
            u.transform.position = far ? state.p : Vector3.Lerp(u.transform.position, state.p, 0.6f);
            u.transform.rotation = Quaternion.Euler(0f, state.giro, 0f);
            u.Status.SetRemote(state.enRed, state.enFase, state.jalado, state.veloz, state.furia);
            if (u.Wallet != null) u.Wallet.SetRemote(state.oro);

            u.GetComponent<HookAbility>()?.SetRemoteCooldown(state.recargaGarfio);
            u.GetComponent<NetAbility>()?.SetRemoteCooldown(state.recargaRed);
            u.GetComponent<DashAbility>()?.SetRemoteCooldown(state.recargaFase);
            u.GetComponent<ShieldAbility>()?.SetRemote(state.escudo, state.esperaEscudo);
        }

        gm.ApplyRemote(s.kills0, s.kills1, s.rondas0, s.rondas1, s.ronda, (GameState)s.fase);
        DibujarProyectiles(s.proyectiles);
    }

    // Garfios y redes del invitado: solo el dibujo, sin choques
    void DibujarProyectiles(List<ProyectilRed> list)
    {
        var alive = new HashSet<int>();
        foreach (ProyectilRed p in list)
        {
            Unit owner = At(p.dueno);
            if (owner == null) continue;
            alive.Add(p.id);

            if (!ghosts.TryGetValue(p.id, out GameObject ghost) || ghost == null)
            {
                ghost = CrearFantasma(owner, p);
                if (ghost == null) continue;
                ghosts[p.id] = ghost;
                owner.GetComponent<SpriteCharacter>()?.OnThrow();
                AudioManager.Play(p.esRed ? Sfx.Red : Sfx.GarfioLanzar);
            }

            Vector3 direction = p.p - ghost.transform.position;
            ghost.transform.position = p.p;
            if (p.esRed) ghost.transform.Rotate(Vector3.up, 540f * SendInterval, Space.World);

            var line = ghost.GetComponent<LineRenderer>();
            var hook = owner.GetComponent<HookAbility>();
            if (!p.esRed && line != null && hook != null)
            {
                line.SetPosition(0, hook.ChainOrigin);
                line.SetPosition(1, p.p);
                Vector3 outward = p.p - hook.ChainOrigin;
                outward.y = 0f;
                if (direction.sqrMagnitude > 0f && outward.sqrMagnitude > 0.01f) ghost.transform.rotation = Quaternion.LookRotation(outward);
            }
        }

        foreach (int id in ghosts.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            if (ghosts[id] != null) Destroy(ghosts[id]);
            ghosts.Remove(id);
        }
    }

    static GameObject CrearFantasma(Unit owner, ProyectilRed p)
    {
        if (p.esRed)
        {
            var net = owner.GetComponent<NetAbility>();
            if (net == null || net.Prefab == null) return null;
            NetProjectile copy = Instantiate(net.Prefab, p.p, Quaternion.identity);
            GameObject go = copy.gameObject;
            DestroyImmediate(copy);
            return go;
        }

        var hook = owner.GetComponent<HookAbility>();
        if (hook == null || hook.Prefab == null) return null;
        HookProjectile projectile = Instantiate(hook.Prefab, p.p, owner.transform.rotation);
        GameObject ghost = projectile.gameObject;
        DestroyImmediate(projectile);
        var line = ghost.GetComponent<LineRenderer>();
        line.positionCount = 2;
        line.useWorldSpace = true;
        return ghost;
    }
}
