using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class CicloDia : MonoBehaviour
{
    [Range(0f, 24f)] public float horaAmanecer = 6.5f;
    [Range(0f, 24f)] public float horaAnochecer = 19f;
    public float giroSol = -30f;
    public Color colorAtardecer = new Color(1f, 0.55f, 0.3f);

    [Serializable]
    public class CieloHora
    {
        public Material cielo;
        [Range(0f, 24f)] public float hora;
    }

    public List<CieloHora> cielos = new List<CieloHora>();
    [Range(0.1f, 4f)] public float horasTransicion = 1.5f;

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
    Material mezcla;
    Camera camara;
    float siguienteAmbiente;
    static readonly (string nombre, float hora)[] CielosPorDefecto =
        { ("Cloudymorning", 6f), ("CasualDay", 9f), ("CloudedSunGlow", 17f), ("CoriolisNight4k", 19.5f) };

    void Reset() => CargarCielosPorDefecto();

    void CargarCielosPorDefecto()
    {
#if UNITY_EDITOR
        cielos.Clear();
        foreach (var (nombre, hora) in CielosPorDefecto)
        {
            string guid = UnityEditor.AssetDatabase.FindAssets($"{nombre} t:Material").FirstOrDefault();
            if (guid == null) continue;
            var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
            if (m != null) cielos.Add(new CieloHora { cielo = m, hora = hora });
        }
#endif
    }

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
        camara = Camera.main;

        if (cielos.Count == 0) CargarCielosPorDefecto();
        cielos = cielos.Where(c => c.cielo != null && c.cielo.HasProperty("_Tex")).OrderBy(c => c.hora).ToList();
        var shader = Shader.Find("Skybox/CubemapMezcla");
        if (cielos.Count > 0 && shader != null) mezcla = new Material(shader) { name = "Cielo_Mezcla" };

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

        ActualizarCielo(h);

        if (noche || sol == null || intensidadSol < 0f) return;
        float t = Mathf.InverseLerp(horaAmanecer, horaAnochecer, h);
        sol.transform.rotation = Quaternion.Euler(Mathf.Lerp(8f, 172f, t), giroSol, 0f);
        float alto = Mathf.Sin(t * Mathf.PI);
        float crepusculo = Mathf.Max(Mathf.InverseLerp(horaAnochecer - 1f, horaAnochecer, h), 1f - Mathf.InverseLerp(horaAmanecer, horaAmanecer + 1f, h));
        sol.intensity = intensidadSol * Mathf.Lerp(0.35f, 1f, alto) * Mathf.Lerp(1f, 0.2f, crepusculo);
        sol.color = Color.Lerp(colorAtardecer, colorSol, Mathf.Clamp01(alto * 2f));
    }

    void ActualizarCielo(float h)
    {
        if (mezcla == null) return;
        int n = cielos.Count;
        int siguiente = cielos.FindIndex(c => c.hora > h);
        if (siguiente < 0) siguiente = 0;
        int actual = (siguiente - 1 + n) % n;

        float faltan = cielos[siguiente].hora - h;
        if (faltan < 0f) faltan += 24f;
        float t = n > 1 ? Mathf.SmoothStep(0f, 1f, 1f - Mathf.Clamp01(faltan / horasTransicion)) : 0f;

        Copiar(cielos[actual].cielo, "A");
        Copiar(cielos[siguiente].cielo, "B");
        mezcla.SetFloat("_Mezcla", t);

        if (RenderSettings.skybox != mezcla) RenderSettings.skybox = mezcla;
        if (camara != null && camara.clearFlags != CameraClearFlags.Skybox) camara.clearFlags = CameraClearFlags.Skybox;
        if (Time.time >= siguienteAmbiente)
        {
            siguienteAmbiente = Time.time + 1f;
            DynamicGI.UpdateEnvironment();
        }
    }

    void Copiar(Material origen, string lado)
    {
        mezcla.SetTexture("_Tex" + lado, origen.GetTexture("_Tex"));
        if (origen.HasProperty("_Tint")) mezcla.SetColor("_Tint" + lado, origen.GetColor("_Tint"));
        if (origen.HasProperty("_Exposure")) mezcla.SetFloat("_Exposure" + lado, origen.GetFloat("_Exposure"));
        if (origen.HasProperty("_Rotation")) mezcla.SetFloat("_Rotation" + lado, origen.GetFloat("_Rotation"));
    }
}
