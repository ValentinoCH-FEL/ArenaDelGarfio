using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Tutorial para jugadores nuevos (en el mapa Chimborazo): se aprende cada control con un muñeco de práctica.
// Cada paso espera a que el jugador lo haga de verdad antes de pasar al siguiente.
public class Tutorial : MonoBehaviour
{
    public const string DoneKey = "tutorial_hecho";
    public static bool Hecho => PlayerPrefs.GetInt(DoneKey, 0) == 1;

    const int TotalPasos = 8;

    GameManager gm;
    Unit player, dummy;
    BotController bot;
    RuneSpawner spawner;
    TMP_Text title, body, feedback;
    GameObject panel;
    TMP_FontAsset font;
    int paso;
    bool sawRoot, sawPhaseDodge, shopWasOpen;
    Rune rune;

    void Start()
    {
        gm = GameManager.Instance;
        gm.killsToWinRound = 9999;   // En el tutorial no se gana por kills
        gm.respawnDelay = 1.5f;
        gm.showRespawnTimers = false;
        player = Unit.FindPlayer();

        // Solo queda el jugador y un enemigo (el muñeco de práctica)
        var enemies = Unit.All.Where(u => u != null && u.IsEnemyOf(player)).OrderBy(u => Mathf.Abs(u.SpawnPosition.x - player.SpawnPosition.x)).ToList();
        dummy = enemies.FirstOrDefault();
        foreach (Unit u in Unit.All.ToArray())
            if (u != null && u != player && u != dummy) Destroy(u.gameObject);
        if (dummy != null)
        {
            dummy.displayName = "Muñeco de práctica";
            bot = dummy.GetComponent<BotController>();
            if (bot != null) { bot.holdStill = true; bot.holdFire = true; }
        }

        spawner = FindAnyObjectByType<RuneSpawner>();
        if (spawner != null) spawner.enabled = false;

        TMP_Text any = FindAnyObjectByType<TextMeshProUGUI>();
        font = any != null ? any.font : null;
        BuildPanel();
        StartCoroutine(Run());
    }

    void LateUpdate()
    {
        if (bot != null) bot.dodgeChance = 0f; // El muñeco nunca esquiva

        // Señales que se miran en cada cuadro
        if (dummy != null && dummy.IsAlive && dummy.Status.IsRooted) sawRoot = true;
        if (player != null && player.IsAlive && player.Status.IsPhased)
            foreach (var h in HookProjectile.Active)
                if (h != null && h.Ability != null && h.Ability.Owner != player && FlatDistance(h.transform.position, player.transform.position) < 3.5f)
                    sawPhaseDodge = true;
        if (ShopUI.IsOpen) shopWasOpen = true;
    }

    static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    IEnumerator Run()
    {
        yield return new WaitUntil(() => gm.State == GameState.Jugando);

        // 1. Moverse
        Vector3 start = player.transform.position;
        Show(1, "MOVERSE", "Camina con <b>W A S D</b> (o las flechas de voz).\nTu lado es la orilla de abajo: el río no se puede cruzar.");
        yield return new WaitUntil(() => player.IsAlive && FlatDistance(player.transform.position, start) > 4f);
        yield return Bien("¡Bien!");

        // 2. Garfio contra el muñeco quieto
        int kills = MatchStats.Kills;
        Show(2, "EL GARFIO", "Apunta con el <b>mouse</b> y lanza el garfio con <b>clic izquierdo</b> (o <b>Q</b>).\n" +
                             "Engancha al muñeco del otro lado del río. <color=#FFD24A>Un garfiazo elimina al instante.</color>");
        yield return new WaitUntil(() => MatchStats.Kills > kills);
        yield return Bien("¡Eliminado! Así se gana: el primer bando en llegar a 10 kills gana la ronda.");

        // 3. Red + garfio contra el muñeco que camina
        if (bot != null) bot.holdStill = false;
        sawRoot = false;
        kills = MatchStats.Kills;
        Show(3, "LA RED", "Ahora el muñeco se mueve. Lánzale la <b>red</b> con <b>clic derecho</b> (o <b>E</b>):\n" +
                          "lo deja quieto 2.5 s. Luego remátalo con el garfio.");
        yield return new WaitUntil(() => sawRoot && MatchStats.Kills > kills);
        yield return Bien("¡Combo perfecto! Red + garfio casi nunca falla.");

        // 4. Fase para esquivar
        if (bot != null) { bot.holdStill = true; bot.holdFire = false; bot.extraHookDelay = 2.5f; }
        sawPhaseDodge = false;
        Show(4, "LA FASE", "¡Cuidado, ahora el enemigo te ataca! Cuando venga su garfio pulsa <b>ESPACIO</b>:\n" +
                           "te vuelves intocable 1.5 s y el garfio te atraviesa.");
        yield return new WaitUntil(() => sawPhaseDodge);
        yield return Bien("¡Esquivado! La Fase tarda 6 s en volver.");

        // 5. Escudo para reflejar
        int reflects = MatchStats.Reflects;
        Show(5, "EL ESCUDO", "Pulsa <b>F</b> justo antes de que te toque el garfio:\n" +
                             "el escudo lo <b>refleja</b> y deja aturdido al que lo lanzó. ¡Ahí aprovechas!");
        yield return new WaitUntil(() => MatchStats.Reflects > reflects);
        yield return Bien("¡Reflejado! El escudo tarda 10 s en volver.");

        // 6. Runa del río
        if (bot != null) bot.holdFire = true;
        int runes = MatchStats.Runes;
        Show(6, "LAS RUNAS", "En el río flotan <b>runas</b>. Engánchala con el garfio para traerla:\n" +
                             "<color=#33E6FF>velocidad</color>, <color=#FF4040>furia</color> (recargas al doble), <color=#FFD24A>oro</color> o <color=#BF80FF>escudo</color> listo.");
        while (MatchStats.Runes == runes)
        {
            if (rune == null && spawner != null && spawner.RunePrefab != null)
            {
                Vector3 p = new Vector3(Mathf.Clamp(player.transform.position.x, -12f, 12f), spawner.height, 0f);
                rune = Instantiate(spawner.RunePrefab, p, Quaternion.identity);
                rune.Setup(RuneType.Velocidad);
            }
            yield return null;
        }
        yield return Bien("¡Runa tomada! Aparece una cada 20 s.");

        // 7. Tienda
        if (player.Wallet != null && player.Wallet.Gold < 300) player.Wallet.Add(300 - player.Wallet.Gold);
        shopWasOpen = false;
        Show(7, "LA TIENDA", "Ganas oro con el tiempo y con cada kill. Pulsa <b>B</b> para abrir la <b>tienda</b>,\n" +
                             "compra una mejora y ciérrala con <b>B</b> otra vez.");
        yield return new WaitUntil(() => shopWasOpen && !ShopUI.IsOpen);
        yield return Bien("¡Listo! Las mejoras duran toda la partida.");

        // 8. Práctica final
        if (bot != null) { bot.holdStill = false; bot.holdFire = false; bot.extraHookDelay = 1f; }
        kills = MatchStats.Kills;
        Show(8, "¡A PRACTICAR!", "Ya sabes todo. Elimina <b>3 veces</b> al enemigo para terminar.\n" +
                                 "Recuerda: muévete de lado para que no te atrapen.");
        while (MatchStats.Kills < kills + 3)
        {
            body.text = $"Ya sabes todo. Elimina <b>3 veces</b> al enemigo para terminar.  <color=#FFD24A>{MatchStats.Kills - kills}/3</color>\n" +
                        "Recuerda: muévete de lado para que no te atrapen.";
            yield return null;
        }

        PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.Save();
        AudioManager.Play(Sfx.Victoria);
        if (bot != null) { bot.holdStill = true; bot.holdFire = true; }
        Finish();
    }

    // ---------------------------------------------------------------------------------------------
    // Interfaz
    // ---------------------------------------------------------------------------------------------

    void BuildPanel()
    {
        Canvas canvas = ScreenCanvas();
        if (canvas == null) return;
        RectTransform box = UIPixel.Nodo(canvas.transform, "Tutorial");
        // Tarjeta de misión a la izquierda: así nunca tapa al jugador ni a los enemigos
        UIPixel.Colocar(box, new Vector2(0f, 0.5f), new Vector2(18f, 40f), new Vector2(430f, 360f));
        box.gameObject.AddComponent<Image>().color = new Color(0.05f, 0.06f, 0.12f, 0.9f);
        UIPixel.Enmarcar(box.gameObject, UIPixel.Naranja);
        panel = box.gameObject;

        title = UIPixel.Texto(box, "Titulo", "", 30f, new Vector2(0f, -12f), new Vector2(400f, 84f), font, UIPixel.Naranja);
        body = UIPixel.Texto(box, "Texto", "", 23f, new Vector2(0f, -104f), new Vector2(396f, 220f), font);
        body.alignment = TextAlignmentOptions.TopLeft;
        feedback = UIPixel.Texto(canvas.transform, "TutorialBien", "", 40f, Vector2.zero, new Vector2(1100f, 110f), font, new Color(0.49f, 0.99f, 0.54f));
        UIPixel.Colocar(feedback.rectTransform, new Vector2(0.5f, 0f), new Vector2(120f, 190f), new Vector2(1100f, 110f)); // Sobre la barra de habilidades
        feedback.outlineWidth = 0.25f;
        feedback.outlineColor = Color.black;

        var hint = UIPixel.Texto(box, "Salir", "Esc: pausa / salir del tutorial", 18f, new Vector2(0f, -328f), new Vector2(400f, 26f), font, new Color(0.6f, 0.65f, 0.75f));
    }

    // El lienzo de la interfaz (no el de las barras que flotan sobre los personajes)
    static Canvas ScreenCanvas() =>
        FindObjectsByType<Canvas>().FirstOrDefault(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay);

    void Show(int step, string head, string text)
    {
        paso = step;
        if (title != null) title.text = $"<size=70%><color=#C9D3E6>TUTORIAL · PASO {paso} DE {TotalPasos}</color></size>\n{head}";
        if (body != null) body.text = text;
        if (panel != null) panel.SetActive(true);
    }

    IEnumerator Bien(string message)
    {
        AudioManager.Play(Sfx.Moneda);
        if (feedback != null) feedback.text = message;
        yield return new WaitForSeconds(2f);
        if (feedback != null) feedback.text = "";
    }

    void Finish()
    {
        if (panel != null) panel.SetActive(false);
        Canvas canvas = ScreenCanvas();
        if (canvas == null) return;

        RectTransform box = UIPixel.Ventana(canvas.transform, "TutorialFin", new Vector2(980f, 460f));
        UIPixel.Texto(box, "Titulo", "¡TUTORIAL COMPLETO!", 60f, new Vector2(0f, -40f), new Vector2(940f, 80f), font, new Color(1f, 0.85f, 0.2f));
        UIPixel.Texto(box, "Texto", "Ya estás listo para la guerra civil inca.\nEmpieza la campaña contra los bots o juega en línea con tus amigos.",
                      28f, new Vector2(0f, -140f), new Vector2(900f, 100f), font);
        UIPixel.Boton(box, "Batalla", "¡A la batalla!", new Vector2(-220f, -300f), new Vector2(400f, 80f), font, () =>
        {
            AudioManager.Play(Sfx.Click);
            GameSession.Mode = GameMode.Clasico;
            SceneLoader.Load(Niveles.Escenas[0]);
        }, UIPixel.Naranja);
        UIPixel.Boton(box, "Menu", "Menú principal", new Vector2(220f, -300f), new Vector2(400f, 80f), font, () =>
        {
            AudioManager.Play(Sfx.Click);
            SceneLoader.Load("MainMenu");
        });
    }
}
