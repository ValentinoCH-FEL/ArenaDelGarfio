using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

// Modo Historia: antes de la primera ronda de cada capítulo se cuenta qué pasó de verdad en ese lugar.
// Se cierra sola a los 9 segundos o con un clic / una tecla.
public static class IntroCapitulo
{
    public static IEnumerator Mostrar()
    {
        Canvas canvas = Object.FindObjectsByType<Canvas>()
            .FirstOrDefault(c => c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay);
        if (canvas == null) yield break;

        Niveles.Capitulo c = Niveles.CapituloActual;
        TMP_Text any = Object.FindAnyObjectByType<TextMeshProUGUI>();
        TMP_FontAsset font = any != null ? any.font : null;

        RectTransform box = UIPixel.Ventana(canvas.transform, "IntroCapitulo", new Vector2(1240f, 600f));
        UIPixel.Texto(box, "Capitulo", $"CAPÍTULO {Niveles.Actual + 1} DE {Niveles.Capitulos.Length}  ·  {c.anio}", 30f,
                      new Vector2(0f, -30f), new Vector2(1180f, 44f), font, new Color(0.79f, 0.83f, 0.9f));
        UIPixel.Texto(box, "Lugar", c.lugar.ToUpper(), 76f, new Vector2(0f, -78f), new Vector2(1180f, 90f), font, UIPixel.Naranja);
        UIPixel.Texto(box, "Titulo", c.titulo, 36f, new Vector2(0f, -170f), new Vector2(1180f, 50f), font, new Color(1f, 0.86f, 0.35f));
        TMP_Text story = UIPixel.Texto(box, "Historia", c.historia, 30f, new Vector2(0f, -240f), new Vector2(1120f, 190f), font);
        story.textWrappingMode = TextWrappingModes.Normal;
        UIPixel.Texto(box, "Objetivo", "<color=#7CFC8A>Objetivo:</color> " + c.objetivo, 32f,
                      new Vector2(0f, -450f), new Vector2(1180f, 50f), font);
        UIPixel.Texto(box, "Seguir", "Clic o cualquier tecla para empezar", 22f, new Vector2(0f, -540f),
                      new Vector2(1180f, 34f), font, new Color(0.6f, 0.65f, 0.75f));

        AudioManager.Play(Sfx.InicioRonda);
        float until = Time.unscaledTime + 9f;
        yield return new WaitForSecondsRealtime(0.6f); // Que no se cierre con el clic que abrió el capítulo
        while (Time.unscaledTime < until)
        {
            bool pressed = (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                        || (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame);
            if (pressed) break;
            yield return null;
        }
        if (box != null) Object.Destroy(box.parent.gameObject);
    }
}
