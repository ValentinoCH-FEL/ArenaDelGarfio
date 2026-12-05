using System.Collections.Generic;
using UnityEngine;

// Runa que flota en el río. Hay que engancharla con el garfio para traerla y recibir su poder.
public enum RuneType { Velocidad, Furia, Oro, Escudo }

[RequireComponent(typeof(Collider))]
public class Rune : MonoBehaviour
{
    public static readonly List<Rune> Active = new List<Rune>();
    public static readonly string[] Names = { "Velocidad", "Furia", "Oro", "Escudo" };
    static readonly Color[] Colors =
    {
        new Color(0.2f, 0.9f, 1f),   // Velocidad
        new Color(1f, 0.25f, 0.25f), // Furia: el garfio recarga el doble de rápido
        new Color(1f, 0.85f, 0.2f),  // Oro
        new Color(0.75f, 0.5f, 1f),  // Escudo: listo al instante
    };

    [SerializeField] Renderer visual;
    public float hasteSeconds = 8f;
    public float furySeconds = 10f;
    public int gold = 150;

    public RuneType Type { get; private set; }
    public bool IsGrabbed { get; private set; }
    public string DisplayName => Names[(int)Type];

    Vector3 basePosition;
    Color baseColor;

    void OnEnable() { Active.Add(this); }
    void OnDisable() { Active.Remove(this); }

    public void Setup(RuneType type)
    {
        Type = type;
        basePosition = transform.position;
        SetColor(Colors[(int)type]);
    }

    // Cada tipo de runa tiene su color; en el modo Memoria se encienden al mostrar la secuencia
    public void SetColor(Color color)
    {
        baseColor = color;
        ApplyColor(color);
    }

    public void SetHighlight(Color color, bool on)
    {
        ApplyColor(on ? color : baseColor);
    }

    // La runa en pixel art (chakana) es un sprite; si fuera un modelo se pinta su material
    void ApplyColor(Color color)
    {
        if (visual is SpriteRenderer sprite) sprite.color = color;
        else if (visual != null) visual.material.SetColor("_BaseColor", color);
    }

    void Update()
    {
        if (IsGrabbed) return;
        transform.Rotate(0f, 90f * Time.deltaTime, 0f);
        transform.position = basePosition + Vector3.up * Mathf.Sin(Time.time * 2f) * 0.2f;
    }

    public void Grab()
    {
        IsGrabbed = true;
        var col = GetComponent<Collider>();
        if (col != null) col.enabled = false;
    }

    public void ApplyTo(Unit unit)
    {
        switch (Type)
        {
            case RuneType.Velocidad: unit.Status.AddHaste(hasteSeconds); break;
            case RuneType.Furia: unit.Status.AddFury(furySeconds); break;
            case RuneType.Oro: if (unit.Wallet != null) unit.Wallet.Add(gold); break;
            case RuneType.Escudo: unit.GetComponent<ShieldAbility>()?.ResetCooldown(); break;
        }
        if (unit.isPlayer) MatchStats.Runes++;
        AudioManager.Play(Sfx.Runa);
        RuneSpawner.NotifyTaken(unit, this);
        Destroy(gameObject);
    }
}
