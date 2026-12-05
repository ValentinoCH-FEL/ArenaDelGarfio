using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Menú "En línea": crear una sala (muestra el código) o unirse escribiendo el código.
// Entran hasta 4 personas, 2 por bando; los puestos vacíos los ocupan bots.
public class PantallaEnLinea : MonoBehaviour
{
    static readonly Color Cusco = new Color(0.31f, 0.64f, 1f);
    static readonly Color Quito = new Color(1f, 0.42f, 0.38f);

    TMP_Text estado, codigo;
    TMP_InputField campo;
    Button crear, unirse;
    GameObject niveles, entrada;
    readonly TMP_Text[] puestos = new TMP_Text[PartidaEnLinea.Puestos];
    readonly Image[] fondos = new Image[PartidaEnLinea.Puestos];
    IServicioRed red;

    public static void Mostrar(Transform canvas, TMP_FontAsset font)
    {
        PartidaEnLinea.Suscribir();
        RectTransform box = UIPixel.Ventana(canvas, "EnLinea", new Vector2(1180f, 860f));
        box.parent.gameObject.AddComponent<PantallaEnLinea>().Construir(box, font);
    }

    void Construir(RectTransform box, TMP_FontAsset font)
    {
        UIPixel.Texto(box, "Titulo", "PARTIDA EN LÍNEA", 50f, new Vector2(0f, -26f), new Vector2(1100f, 64f), font, UIPixel.Naranja);
        UIPixel.Texto(box, "Ayuda", "De 2 a 4 jugadores, 2 contra 2. Haz clic en un puesto libre para elegir tu bando; los vacíos son bots.", 24f,
                      new Vector2(0f, -92f), new Vector2(1100f, 40f), font, new Color(0.82f, 0.86f, 0.93f));

        // Crear o unirse
        RectTransform row = UIPixel.Nodo(box, "Entrada");
        UIPixel.Estirar(row);
        entrada = row.gameObject;
        crear = UIPixel.Boton(row, "Crear", "Crear sala", new Vector2(-300f, -150f), new Vector2(420f, 76f), font, () =>
        {
            AudioManager.Play(Sfx.Click);
            Esperar("Creando la sala...");
            red.CrearSala();
        }, UIPixel.Naranja);
        campo = UIPixel.Campo(row, "Campo", "Código", new Vector2(150f, -150f), new Vector2(260f, 76f), font);
        campo.characterLimit = 12;
        unirse = UIPixel.Boton(row, "Unirse", "Unirse", new Vector2(400f, -150f), new Vector2(220f, 76f), font, () =>
        {
            AudioManager.Play(Sfx.Click);
            Esperar("Entrando a la sala...");
            red.UnirseASala(campo.text);
        });

        codigo = UIPixel.Texto(box, "Codigo", "", 64f, new Vector2(0f, -240f), new Vector2(1000f, 80f), font, new Color(1f, 0.86f, 0.35f));

        // Los 4 puestos: Cusco a la izquierda, Quito a la derecha
        UIPixel.Texto(box, "Cusco", "CUSCO (Huáscar)", 30f, new Vector2(-280f, -330f), new Vector2(500f, 40f), font, Cusco);
        UIPixel.Texto(box, "Quito", "QUITO (Atahualpa)", 30f, new Vector2(280f, -330f), new Vector2(500f, 40f), font, Quito);
        for (int p = 0; p < PartidaEnLinea.Puestos; p++)
        {
            float x = PartidaEnLinea.EquipoDe(p) == TeamId.Azul ? -280f : 280f;
            float y = p < 2 ? -380f : -460f;
            RectTransform slot = UIPixel.Nodo(box, "Puesto" + p);
            UIPixel.Colocar(slot, new Vector2(0.5f, 1f), new Vector2(x, y), new Vector2(500f, 66f));
            fondos[p] = slot.gameObject.AddComponent<Image>();
            UIPixel.Enmarcar(slot.gameObject, UIPixel.Borde);
            int puesto = p;
            Button elegir = slot.gameObject.AddComponent<Button>();
            elegir.targetGraphic = fondos[p];
            elegir.onClick.AddListener(() =>
            {
                AudioManager.Play(Sfx.Click);
                PartidaEnLinea.ElegirPuesto(puesto);
            });
            puestos[p] = UIPixel.Texto(slot, "Nombre", "", 30f, Vector2.zero, Vector2.zero, font);
            UIPixel.Estirar(puestos[p].rectTransform);
            puestos[p].verticalAlignment = VerticalAlignmentOptions.Middle;
        }

        estado = UIPixel.Texto(box, "Estado", "", 28f, new Vector2(0f, -548f), new Vector2(1100f, 80f), font);

        // Solo el anfitrión elige el nivel, cuando ya entró alguien más
        RectTransform levels = UIPixel.Nodo(box, "Niveles");
        UIPixel.Estirar(levels);
        for (int i = 0; i < Niveles.Escenas.Length; i++)
        {
            string scene = Niveles.Escenas[i];
            UIPixel.Boton(levels, scene, "Jugar en " + Niveles.Nombres[i], new Vector2((i - 1) * 370f, -650f), new Vector2(350f, 70f), font, () =>
            {
                AudioManager.Play(Sfx.Click);
                PartidaEnLinea.Empezar(scene);
            }, UIPixel.Naranja);
        }
        niveles = levels.gameObject;
        niveles.SetActive(false);

        UIPixel.Boton(box, "Volver", "Volver", new Vector2(0f, -760f), new Vector2(300f, 66f), font, () =>
        {
            AudioManager.Play(Sfx.Click);
            red.Salir();
            Destroy(gameObject);
        });

        red = ServicioRed.Actual;
        red.AlCrearSala += SalaCreada;
        red.AlConectarseOtroJugador += Conectado;
        red.AlDesconectarse += Desconectado;
        red.AlFallar += Fallo;
        PartidaEnLinea.AlCambiarSala += Refrescar;
        PartidaEnLinea.AlRechazar += Rechazado;
        Refrescar();
    }

    void OnDestroy()
    {
        PartidaEnLinea.AlCambiarSala -= Refrescar;
        PartidaEnLinea.AlRechazar -= Rechazado;
        if (red == null) return;
        red.AlCrearSala -= SalaCreada;
        red.AlConectarseOtroJugador -= Conectado;
        red.AlDesconectarse -= Desconectado;
        red.AlFallar -= Fallo;
    }

    // Dibuja quién está en cada puesto
    void Refrescar()
    {
        bool enSala = red != null && (red.Conectado || red.SoyAnfitrion);
        int yo = PartidaEnLinea.MiPuesto;
        for (int p = 0; p < PartidaEnLinea.Puestos; p++)
        {
            string n = PartidaEnLinea.Nombres[p];
            bool persona = !string.IsNullOrEmpty(n);
            Color team = PartidaEnLinea.EquipoDe(p) == TeamId.Azul ? Cusco : Quito;
            fondos[p].color = persona ? new Color(team.r * 0.5f, team.g * 0.5f, team.b * 0.5f) : new Color(0.15f, 0.16f, 0.2f);
            string label = persona ? $"<noparse>{n}</noparse>"
                         : enSala ? "<color=#8C93A3>Bot</color> <size=65%><color=#C9D3E6>(clic para sentarte)</color></size>"
                         : "<color=#5C6273>-</color>";
            if (persona && p == AnfitrionEn()) label += " <size=70%><color=#FFD24A>(anfitrión)</color></size>";
            if (persona && enSala && p == yo) label += " <size=70%><color=#7CFC8A>(tú)</color></size>";
            puestos[p].text = label;
        }

        int personas = PartidaEnLinea.Personas;
        if (red != null && red.SoyAnfitrion)
        {
            niveles.SetActive(personas >= 2);
            if (codigo.text != "")
                estado.text = personas >= 2 ? $"{personas} jugadores en la sala. Elige el nivel para empezar (o espera a más)."
                                            : "Comparte el código. Esperando jugadores...";
        }
    }

    // El anfitrión es el único que no llegó por la red: si soy yo, es mi puesto; si no, el que no es de un invitado
    // (desde la sala del invitado no se sabe, así que se marca el puesto que el anfitrión mandó primero con nombre)
    int AnfitrionEn() => red != null && red.SoyAnfitrion ? PartidaEnLinea.MiPuesto : PartidaEnLinea.PuestoAnfitrion;

    void Esperar(string message)
    {
        estado.text = message;
        codigo.text = "";
        crear.interactable = unirse.interactable = false;
    }

    void SalaCreada(string code)
    {
        codigo.text = code;
        entrada.SetActive(false);
        Refrescar();
    }

    void Conectado()
    {
        if (red.SoyAnfitrion) { Refrescar(); return; }
        entrada.SetActive(false);
        estado.text = "¡Estás en la sala! Esperando a que el anfitrión elija el nivel...";
        Refrescar();
    }

    void Desconectado() => Reiniciar("Se cerró la conexión");

    void Rechazado(string message) => Reiniciar(message);

    void Fallo(string message) => Reiniciar(message);

    void Reiniciar(string message)
    {
        niveles.SetActive(false);
        entrada.SetActive(true);
        crear.interactable = unirse.interactable = true;
        codigo.text = "";
        estado.text = message;
        Refrescar();
    }
}
