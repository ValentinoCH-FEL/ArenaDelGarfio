using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Las rocas grandes de cada mapa: sirven para cubrirse de un garfio, pero tienen vida (3 golpes de garfio)
// y se rompen, así que nadie puede quedarse escondido para siempre. Vuelven a aparecer al rato.
// Al cargar una arena se prepara cada objeto "Roca" (el que choca) junto con su dibujo, que está en el
// mismo lugar: el dibujo se achica y el choque se ajusta a lo que se ve.
public class RocaRompible : MonoBehaviour
{
    public const int VidaMax = 3;
    const float Reaparece = 20f;      // Segundos rota antes de volver
    const float AnchoVisible = 3.2f;  // Ancho de la roca en pantalla (unidades del mundo)

    public static readonly List<RocaRompible> Todas = new List<RocaRompible>();
    public static event Action<int, int> AlCambiar; // índice y vida (en línea se avisa a los invitados)

    public int Vida { get; private set; } = VidaMax;
    public bool Rota => Vida <= 0;

    BoxCollider box;
    NavMeshObstacle obstacle;
    SpriteRenderer dibujo;
    Vector3 escalaDibujo;
    Color colorDibujo = Color.white;
    readonly List<SpriteRenderer> marcas = new List<SpriteRenderer>();
    float vuelveEn, sacudidaHasta;
    Vector3 posicionDibujo;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Instalar()
    {
        SceneManager.sceneLoaded += (s, m) => PrepararEscena();
        PrepararEscena();
    }

    static void PrepararEscena()
    {
        Todas.Clear();
        var dibujos = FindObjectsByType<SpriteRenderer>()
            .Where(r => r.name.StartsWith("roca") && !r.name.StartsWith("roca_chica")).ToList();
        foreach (BoxCollider c in FindObjectsByType<BoxCollider>().Where(b => b.name == "Roca")
                     .OrderBy(b => b.transform.position.x).ThenBy(b => b.transform.position.z))
        {
            Vector3 p = c.transform.position;
            SpriteRenderer sr = dibujos
                .Where(d => Plano(d.transform.position - p).magnitude < 0.5f)
                .OrderBy(d => Plano(d.transform.position - p).magnitude).FirstOrDefault();
            c.gameObject.AddComponent<RocaRompible>().Preparar(c, sr);
        }
    }

    static Vector3 Plano(Vector3 v) { v.y = 0f; return v; }

    void Preparar(BoxCollider c, SpriteRenderer sr)
    {
        box = c;
        dibujo = sr;
        Todas.Add(this);
        var mesh = GetComponent<MeshRenderer>();
        if (mesh != null) mesh.enabled = false; // El cubo 3D de antes no se ve

        // Tamaño: la parte visible del dibujo ocupa ~90 % de ancho y ~78 % de alto de la imagen
        float ancho = AnchoVisible, alto = AnchoVisible * 0.85f, bajar = 0f;
        if (dibujo != null && dibujo.sprite != null)
        {
            Vector2 tam = dibujo.sprite.bounds.size; // A escala 1
            float escala = AnchoVisible / (tam.x * 0.9f);
            dibujo.transform.localScale = Vector3.one * escala * (dibujo.transform.parent != null ? 1f / dibujo.transform.parent.lossyScale.x : 1f);
            escalaDibujo = dibujo.transform.localScale;
            colorDibujo = dibujo.color;
            posicionDibujo = dibujo.transform.position;
            alto = tam.y * escala * 0.78f;
            bajar = tam.y * escala * 0.06f; // Lo visible está un poco por debajo del centro de la imagen
        }

        // El choque cubre casi todo lo que se ve (un poco menos, para no chocar con el aire)
        Vector3 pos = transform.position;
        transform.position = new Vector3(dibujo != null ? posicionDibujo.x : pos.x, pos.y, (dibujo != null ? posicionDibujo.z : pos.z) - bajar);
        transform.rotation = Quaternion.identity;
        transform.localScale = new Vector3(ancho * 0.85f, 2f, alto * 0.75f);
        box.size = Vector3.one;
        box.center = Vector3.zero;

        // Los bots rodean la roca mientras exista
        obstacle = gameObject.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.size = Vector3.one;
        obstacle.carving = true;
        obstacle.carveOnlyStationary = true;

        // Marcas de vida sobre la roca (solo se ven cuando está dañada)
        for (int i = 0; i < VidaMax; i++)
        {
            SpriteRenderer m = PixelArt.CreateFlat(null, "VidaRoca", PixelSprites.Piedra, 3100);
            m.transform.position = new Vector3(transform.position.x + (i - 1) * 0.55f, 2.6f, transform.position.z + alto * 0.5f + 0.3f);
            m.transform.localScale = Vector3.one * 1.6f;
            m.gameObject.SetActive(false);
            marcas.Add(m);
        }
    }

    void OnDestroy()
    {
        Todas.Remove(this);
        foreach (var m in marcas) if (m != null) Destroy(m.gameObject);
    }

    // Un garfio chocó con la roca (lo llama HookProjectile en el anfitrión o sin red)
    public void Golpear(Vector3 punto)
    {
        if (Rota || PartidaEnLinea.EsInvitado) return;
        CambiarVida(Vida - 1, punto);
    }

    void CambiarVida(int vida, Vector3 punto)
    {
        vida = Mathf.Clamp(vida, 0, VidaMax);
        if (vida == Vida) return;
        bool golpe = vida < Vida;
        Vida = vida;
        AlCambiar?.Invoke(Todas.IndexOf(this), Vida);

        if (Rota) Romper();
        else if (golpe)
        {
            sacudidaHasta = Time.time + 0.3f;
            Escombros(punto, 6, 5f);
            AudioManager.Play(Sfx.GarfioPared);
        }
        else Restaurar();
        Pintar();
    }

    void Romper()
    {
        vuelveEn = Time.time + Reaparece;
        box.enabled = false;
        if (obstacle != null) obstacle.enabled = false;
        if (dibujo != null) dibujo.enabled = false;
        Escombros(transform.position, 22, 9f);
        for (int i = 0; i < 8; i++)
            Efectos.Polvo(transform.position + new Vector3(UnityEngine.Random.Range(-1.4f, 1.4f), 0f, UnityEngine.Random.Range(-1f, 1f)));
        CameraFollow.Shake(0.35f, 0.25f);
        AudioManager.Play(Sfx.Muerte);
    }

    void Restaurar()
    {
        box.enabled = true;
        if (obstacle != null) obstacle.enabled = true;
        if (dibujo != null) { dibujo.enabled = true; dibujo.transform.localScale = escalaDibujo * 0.6f; }
        Efectos.Polvo(transform.position);
    }

    void Pintar()
    {
        if (dibujo != null)
        {
            // Cada golpe la oscurece un poco (como si se agrietara)
            float d = 1f - 0.18f * (VidaMax - Vida);
            dibujo.color = new Color(colorDibujo.r * d, colorDibujo.g * d * 0.97f, colorDibujo.b * d * 0.93f, colorDibujo.a);
        }
        for (int i = 0; i < marcas.Count; i++)
        {
            marcas[i].gameObject.SetActive(!Rota && Vida < VidaMax);
            marcas[i].color = i < Vida ? Color.white : new Color(0.25f, 0.22f, 0.2f, 0.8f);
        }
    }

    static void Escombros(Vector3 pos, int cuantos, float fuerza)
    {
        for (int i = 0; i < cuantos; i++)
        {
            Vector2 d = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(fuerza * 0.4f, fuerza);
            Particula.Crear(PixelSprites.Piedra, pos + Vector3.up, new Vector3(d.x, 0f, d.y), UnityEngine.Random.Range(0.35f, 0.7f),
                            UnityEngine.Random.Range(1.2f, 2.2f), 0.5f, 3040);
        }
    }

    void Update()
    {
        // Tiembla un momento después de cada golpe
        if (dibujo != null && !Rota)
        {
            Vector3 p = posicionDibujo;
            if (Time.time < sacudidaHasta) p += new Vector3(Mathf.Sin(Time.time * 90f) * 0.12f, 0f, 0f);
            dibujo.transform.position = p;
            // Al volver crece hasta su tamaño
            dibujo.transform.localScale = Vector3.MoveTowards(dibujo.transform.localScale, escalaDibujo, Time.deltaTime * 3f);
        }

        // Rota: vuelve cuando pasó el tiempo y no hay nadie encima (el anfitrión decide)
        if (Rota && !PartidaEnLinea.EsInvitado && Time.time >= vuelveEn && !HayAlguienEncima())
            CambiarVida(VidaMax, transform.position);
    }

    bool HayAlguienEncima()
    {
        Vector3 c = transform.position, half = transform.localScale * 0.5f + new Vector3(0.7f, 0f, 0.7f);
        foreach (Unit u in Unit.All)
        {
            if (u == null || !u.IsAlive) continue;
            Vector3 p = u.transform.position;
            if (Mathf.Abs(p.x - c.x) < half.x && Mathf.Abs(p.z - c.z) < half.z) return true;
        }
        return false;
    }

    // Al empezar cada ronda todas las rocas vuelven enteras
    public static void RestaurarTodas()
    {
        foreach (var r in Todas.ToArray()) if (r != null) r.CambiarVida(VidaMax, r.transform.position);
    }

    // Invitado en línea: copia la vida que le manda el anfitrión
    public static void Aplicar(int indice, int vida)
    {
        if (indice >= 0 && indice < Todas.Count && Todas[indice] != null) Todas[indice].CambiarVida(vida, Todas[indice].transform.position);
    }
}
