using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class CicloDia : MonoBehaviour
{
    [Range(0f, 24f)] public float horaAmanecer = 6.5f;
    [Range(0f, 24f)] public float horaAnochecer = 19f;
    public float giroSol = -30f;
    public Color colorAtardecer = new Color(1f, 0.55f, 0.3f);

    SimulationClient cliente;
    MonoBehaviour modoNoche;
    Light sol;
    readonly List<Light> lucesCiudad = new List<Light>();
    readonly List<Renderer> brillosEdificios = new List<Renderer>();
    MaterialPropertyBlock apagado;
    static readonly int Emision = Shader.PropertyToID("_EmissionColor");
    static readonly string[] SinTocar = { "TRAFFIC", "CARS", "WALKERS", "SIDEWALKS", "MedianStrips", "Ground" };
    float intensidadSol = -1f;
    Color colorSol;
    int estado = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Instalar()
    {
        var c = FindAnyObjectByType<SimulationClient>();
        if (c != null && c.GetComponent<CicloDia>() == null) c.gameObject.AddComponent<CicloDia>();
    }

    void Start()
    {
        cliente = GetComponent<SimulationClient>();
        modoNoche = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include)
            .FirstOrDefault(m => m.GetType().Name == "ModoNocheNestor");
        var todas = FindObjectsByType<Light>(FindObjectsInactive.Include);
        sol = RenderSettings.sun != null ? RenderSettings.sun : todas.FirstOrDefault(l => l.type == LightType.Directional);
        lucesCiudad.AddRange(todas.Where(l => l.type != LightType.Directional && l.enabled));

        apagado = new MaterialPropertyBlock();
        apagado.SetColor(Emision, Color.black);
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            Transform raiz = r.transform.root;
            if (raiz == transform.root || SinTocar.Any(n => raiz.name.Contains(n))) continue;
            if (r.sharedMaterials.Any(m => m != null && m.HasProperty(Emision) && m.IsKeywordEnabled("_EMISSION")
                && m.GetColor(Emision).maxColorComponent > 0.01f))
                brillosEdificios.Add(r);
        }
    }

    void Update()
    {
        if (cliente == null) return;
        float h = cliente.HoraDecimal;
        if (h < 0f) return;

        bool noche = h >= horaAnochecer || h < horaAmanecer;
        if (estado != (noche ? 1 : 0))
        {
            estado = noche ? 1 : 0;
            if (modoNoche != null) modoNoche.enabled = noche;
            foreach (var l in lucesCiudad) if (l != null) l.enabled = noche;
            foreach (var r in brillosEdificios) if (r != null) r.SetPropertyBlock(noche ? null : apagado);
            if (!noche && sol != null) { intensidadSol = sol.intensity; colorSol = sol.color; }
        }

        if (noche || sol == null || intensidadSol < 0f) return;
        float t = Mathf.InverseLerp(horaAmanecer, horaAnochecer, h);
        sol.transform.rotation = Quaternion.Euler(Mathf.Lerp(8f, 172f, t), giroSol, 0f);
        float alto = Mathf.Sin(t * Mathf.PI);
        float crepusculo = Mathf.Max(Mathf.InverseLerp(horaAnochecer - 1f, horaAnochecer, h), 1f - Mathf.InverseLerp(horaAmanecer, horaAmanecer + 1f, h));
        sol.intensity = intensidadSol * Mathf.Lerp(0.35f, 1f, alto) * Mathf.Lerp(1f, 0.2f, crepusculo);
        sol.color = Color.Lerp(colorAtardecer, colorSol, Mathf.Clamp01(alto * 2f));
    }
}
