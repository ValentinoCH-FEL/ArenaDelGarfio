using UnityEngine;

// Mapas del juego y capítulos del modo Historia.
// Historia: las batallas reales de la guerra civil inca (1529-1532), en orden, desde donde empezó
// (Tomebamba) hasta la batalla final (Quipaipán). Ganar un capítulo abre el siguiente; el avance se guarda.
public static class Niveles
{
    const string Key = "capitulo_desbloqueado";

    // Mapas (Oleadas, Memoria y En línea eligen uno de estos)
    public static readonly string[] Escenas = { "Arena01", "Arena02", "Arena03" };
    public static readonly string[] Nombres = { "Tomebamba", "Apurímac", "Chimborazo" };
    public static readonly string[] Descripciones =
    {
        "Valle de los cañaris, junto al río Tomebamba.",
        "El cañón del gran río, camino al Cusco.",
        "El páramo frío al pie del volcán.",
    };

    public class Capitulo
    {
        public string escena, lugar, anio, titulo, historia, objetivo;
        public int dificultad;   // IA base de los enemigos (1 a 6)
        public int enemigos;     // Soldados de Quito (el mapa trae 2; los demás entran como refuerzos)
        public int kills;        // Kills para ganar cada ronda
    }

    public static readonly Capitulo[] Capitulos =
    {
        new Capitulo
        {
            escena = "Arena01", lugar = "Tomebamba", anio = "1530", titulo = "Donde empezó la guerra",
            historia = "Muerto Huayna Cápac, Huáscar es Inca en el Cusco y Atahualpa manda en el norte. " +
                       "En Tomebamba, tierra de los cañaris, estalla el conflicto: el general Atoc llega desde el Cusco " +
                       "y, según algunos cronistas, llega a apresar a Atahualpa, que escapa.",
            objetivo = "Defiende el río Tomebamba: 2 soldados de Quito.",
            dificultad = 2, enemigos = 2, kills = 8,
        },
        new Capitulo
        {
            escena = "Arena03", lugar = "Mullihambato", anio = "1531", titulo = "Al pie del Chimborazo",
            historia = "Atahualpa reúne a sus generales Quisquis y Chalcuchímac. Cerca de Ambato, al pie del Chimborazo, " +
                       "derrotan al ejército del Cusco y Atoc cae prisionero. Hoy puedes cambiar ese resultado.",
            objetivo = "Resiste a 3 soldados de Quito.",
            dificultad = 3, enemigos = 3, kills = 10,
        },
        new Capitulo
        {
            escena = "Arena02", lugar = "Cotabambas", anio = "1532", titulo = "El cruce del Apurímac",
            historia = "Las tropas de Quito bajan por los Andes hasta el río Apurímac. Huáscar sale del Cusco en persona " +
                       "y en Cotabambas sus soldados hacen retroceder a Quisquis el primer día de combate.",
            objetivo = "Haz retroceder a 3 soldados veteranos de Quito.",
            dificultad = 4, enemigos = 3, kills = 10,
        },
        new Capitulo
        {
            escena = "Arena01", lugar = "Quipaipán", anio = "1532", titulo = "La batalla final",
            historia = "Cerca del Cusco, Chalcuchímac y Quisquis tienden una emboscada y Huáscar es capturado. " +
                       "Ese mismo año Pizarro apresa a Atahualpa en Cajamarca. ¿Salvarás al Cusco?",
            objetivo = "La batalla decisiva: 4 soldados de élite de Quito.",
            dificultad = 5, enemigos = 4, kills = 12,
        },
    };

    // Capítulo que se está jugando (lo elige el menú antes de cargar la escena)
    public static int Actual { get; private set; }
    public static Capitulo CapituloActual => Capitulos[Mathf.Clamp(Actual, 0, Capitulos.Length - 1)];

    // Índice del último capítulo abierto (0 = solo el primero)
    public static int Desbloqueado => Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, Capitulos.Length - 1);
    public static bool EstaAbierto(int capitulo) => capitulo <= Desbloqueado;

    public static bool HaySiguiente => Actual + 1 < Capitulos.Length;

    public static void Jugar(int capitulo)
    {
        Actual = Mathf.Clamp(capitulo, 0, Capitulos.Length - 1);
        GameSession.Mode = GameMode.Historia;
        SceneLoader.Load(Capitulos[Actual].escena);
    }

    public static void JugarSiguiente() { if (HaySiguiente) Jugar(Actual + 1); }

    // Se llama al ganar el capítulo actual
    public static void CompletarActual()
    {
        int next = Actual + 1;
        if (next >= Capitulos.Length || next <= Desbloqueado) return;
        PlayerPrefs.SetInt(Key, next);
        PlayerPrefs.Save();
    }
}
