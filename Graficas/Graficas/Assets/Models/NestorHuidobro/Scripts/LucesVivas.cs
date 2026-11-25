using UnityEngine;

// Hace que las luces hijas "vivan": ondulan suave (agua, neon) o parpadean (advertencias).
public class LucesVivas : MonoBehaviour
{
    public enum Modo { Ondular, Parpadeo }
    public Modo modo = Modo.Ondular;
    [Tooltip("Que tan rapido cambian")] public float velocidad = 1.5f;
    [Tooltip("Cuanto cambian (0 a 1)")] [Range(0f, 1f)] public float cantidad = 0.3f;

    Light[] luces;
    float[] intensidadBase;

    void Start()
    {
        luces = GetComponentsInChildren<Light>();
        intensidadBase = new float[luces.Length];
        for (int i = 0; i < luces.Length; i++) intensidadBase[i] = luces[i].intensity;
    }

    void Update()
    {
        if (luces == null) return;
        float t = Time.time * velocidad;
        for (int i = 0; i < luces.Length; i++)
        {
            if (!luces[i]) continue;
            float f;
            if (modo == Modo.Ondular)
                f = 1f + cantidad * (Mathf.PerlinNoise(t + i * 3.1f, i * 0.7f) * 2f - 1f);
            else
                f = Mathf.Repeat(t + i * 0.15f, 1f) < 0.55f ? 1f : 1f - cantidad;
            luces[i].intensity = intensidadBase[i] * f;
        }
    }
}
