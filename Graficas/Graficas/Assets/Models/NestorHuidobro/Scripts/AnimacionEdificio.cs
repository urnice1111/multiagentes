using System.Collections.Generic;
using UnityEngine;

// Hace que el neon de un edificio "respire" y de vez en cuando falle (parpadeo tipo letrero viejo).
// No cambia los materiales: usa MaterialPropertyBlock, asi que solo se ve en Play.
public class AnimacionEdificio : MonoBehaviour
{
    [Tooltip("Que tan rapido respira el neon")] public float velocidad = 1.2f;
    [Tooltip("Cuanto sube y baja (0 a 1)")] [Range(0f, 1f)] public float cantidad = 0.25f;
    [Tooltip("Probabilidad por segundo de que el letrero falle")] [Range(0f, 1f)] public float fallas = 0.15f;
    public float desfase;

    struct Ranura { public Renderer r; public int indice; public string prop; public Color baseColor; }
    readonly List<Ranura> ranuras = new List<Ranura>();
    MaterialPropertyBlock bloque;
    float finFalla = -1f, intensidadFalla = 1f;

    void Start()
    {
        bloque = new MaterialPropertyBlock();
        foreach (var r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i]; if (!m) continue;
                string p = m.HasProperty("emissiveFactor") ? "emissiveFactor" : m.HasProperty("_EmissionColor") ? "_EmissionColor" : null;
                if (p == null) continue;
                var c = m.GetColor(p); if (c.maxColorComponent < 0.01f) continue;
                ranuras.Add(new Ranura { r = r, indice = i, prop = p, baseColor = c });
            }
        }
        if (desfase == 0f) desfase = Random.value * 10f;
    }

    void Update()
    {
        if (ranuras.Count == 0) return;
        float t = Time.time;
        float f = 1f + cantidad * Mathf.Sin((t + desfase) * velocidad);
        if (t > finFalla && Random.value < fallas * Time.deltaTime)
        {
            finFalla = t + Random.Range(0.05f, 0.25f);
            intensidadFalla = Random.Range(0.05f, 0.4f);
        }
        if (t < finFalla) f *= Mathf.Repeat(t * 37f, 1f) < 0.5f ? intensidadFalla : 1f;
        foreach (var s in ranuras)
        {
            if (!s.r) continue;
            s.r.GetPropertyBlock(bloque, s.indice);
            bloque.SetColor(s.prop, s.baseColor * f);
            s.r.SetPropertyBlock(bloque, s.indice);
        }
    }
}
