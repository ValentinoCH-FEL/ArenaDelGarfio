using UnityEngine;

// Animación de la red cuando atrapa a alguien: cae desde arriba y se cierra sobre el personaje,
// se tensa y se mueve mientras él forcejea (con nudos que tiemblan alrededor) y al soltarse
// se rompe en pedazos de cuerda.
public class RedEnredada : MonoBehaviour
{
    const float Cierre = 0.22f; // Segundos que tarda en cerrarse

    SpriteCharacter owner;
    Unit unit;
    Vector3 baseScale, offset;
    float since;
    readonly SpriteRenderer[] nudos = new SpriteRenderer[4];

    public void Preparar(SpriteCharacter character)
    {
        owner = character;
        unit = character.GetComponent<Unit>();
        baseScale = transform.localScale;
        offset = transform.position - character.transform.position;
        float inv = transform.lossyScale.x > 0.001f ? 1f / transform.lossyScale.x : 1f;
        for (int i = 0; i < nudos.Length; i++)
        {
            nudos[i] = PixelArt.CreateFlat(transform, "Nudo", PixelSprites.Nudo, 2610);
            nudos[i].transform.localScale = Vector3.one * 1.3f * inv;
        }
    }

    void OnEnable()
    {
        since = Time.time;
        if (owner == null) return;
        // Al caer levanta un poco de polvo
        for (int i = 0; i < 4; i++)
            Efectos.Polvo(owner.transform.position + new Vector3(Random.Range(-0.7f, 0.7f), -0.9f, Random.Range(-0.5f, 0.5f)));
    }

    void OnDisable()
    {
        // Se soltó (no si murió o se cerró la escena): la red se rompe en pedazos de cuerda
        if (owner == null || unit == null || !unit.IsAlive || !gameObject.scene.isLoaded || !Application.isPlaying) return;
        Vector3 p = transform.position + Vector3.up;
        for (int i = 0; i < 10; i++)
        {
            Vector2 d = Random.insideUnitCircle.normalized * Random.Range(2f, 6f);
            Particula.Crear(PixelSprites.Cuerda, p, new Vector3(d.x, 0f, d.y), Random.Range(0.3f, 0.55f), 1.6f, 0.6f, 2650);
        }
    }

    void LateUpdate()
    {
        if (baseScale == Vector3.zero || owner == null) return;
        float t = Time.time - since;

        // 1) Cae y se cierra: empieza grande y arriba, y se ajusta al cuerpo
        float close = Mathf.Clamp01(t / Cierre);
        float ease = 1f - (1f - close) * (1f - close);
        float size = Mathf.Lerp(2.1f, 1f, ease);
        float drop = Mathf.Lerp(0.9f, 0f, ease);

        // 2) Ya cerrada: se tensa y se afloja mientras forcejea
        float pull = close >= 1f ? Mathf.Sin(t * 14f) * 0.07f : 0f;
        transform.localScale = new Vector3(baseScale.x * (size + pull), baseScale.y * (size - pull), baseScale.z);
        transform.position = owner.transform.position + offset + new Vector3(Mathf.Sin(t * 38f) * 0.05f, 0f, drop);
        transform.rotation = Quaternion.Euler(90f, 0f, close >= 1f ? Mathf.Sin(t * 9f) * 6f : (1f - ease) * 40f);

        // Los nudos de las esquinas tiemblan con cada tirón
        for (int i = 0; i < nudos.Length; i++)
        {
            if (nudos[i] == null) continue;
            float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
            float r = 0.32f + Mathf.Sin(t * 16f + i * 1.7f) * 0.03f;
            nudos[i].transform.localPosition = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            nudos[i].transform.localRotation = Quaternion.identity;
        }
    }
}
