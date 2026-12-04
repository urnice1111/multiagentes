using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DefaultExecutionOrder(-50)]
public class CicloDia : MonoBehaviour
{
    public enum Estado { Automatico, Mediodia, Atardecer, Noche }

    [Header("Horario")]
    [Range(0f, 24f)] public float horaAmanecer = 6.5f;
    [Range(0f, 24f)] public float horaAnochecer = 19f;
    public float giroSol = -30f;

    [Header("Activadores")]
    public Estado estado = Estado.Automatico;
    public Key teclaMediodia = Key.F1;
    public Key teclaAtardecer = Key.F2;
    public Key teclaNoche = Key.F3;
    public Key teclaAutomatico = Key.F4;
    [Range(0f, 24f)] public float horaMediodia = 13f;
    [Range(0f, 24f)] public float horaAtardecer = 18.3f;
    [Range(0f, 24f)] public float horaNoche = 22f;
    [Range(0.1f, 10f)] public float segundosTransicion = 3f;
    public bool mostrarEstado = true;

    [Header("Mediodía radiante")]
    public float intensidadMediodia = 1.6f;
    [Range(1500f, 20000f)] public float temperaturaMediodia = 6800f;
    [Range(0.5f, 1f)] public float sombraMediodia = 0.85f;
    public float distanciaSombraMediodia = 50f;

    [Header("Atardecer dramático")]
    public float intensidadAtardecer = 1.25f;
    [Range(1500f, 20000f)] public float temperaturaAtardecer = 2600f;
    [Range(0.5f, 1f)] public float sombraAtardecer = 1f;
    [Range(0f, 1f)] public float ambienteAtardecer = 0.45f;
    public float distanciaSombraAtardecer = 35f;
    [Range(1, 4)] public int cascadasAtardecer = 2;

    [Header("Noche cyberpunk")]
    [Range(0f, 1f)] public float intensidadLuna = 0.08f;
    public Color colorLuna = new Color(0.55f, 0.6f, 1f);
    [Range(0f, 1f)] public float ambienteNoche = 0.3f;
    [Range(0f, 1f)] public float brilloEdificiosNoche = 0.6f;
    public float bloomNoche = 1.4f;
    public float bloomDia = 0.1f;
    public float umbralBloom = 1f;

    [Serializable]
    public class CieloHora
    {
        public Material cielo;
        [Range(0f, 24f)] public float hora;
    }

    [Header("Cielos")]
    public List<CieloHora> cielos = new List<CieloHora>();
    [Range(0.1f, 4f)] public float horasTransicion = 1.5f;

    SimulationClient cliente;
    Light sol;
    readonly List<Light> lucesCiudad = new List<Light>();
    readonly Dictionary<Light, float> intensidadBase = new Dictionary<Light, float>();
    HashSet<Light> lucesVivas;
    float nivelLuces = -1f;
    readonly Dictionary<Material, (int propiedad, Color color)> emisivos = new Dictionary<Material, (int, Color)>();
    AnimacionEdificio[] animados;
    ParpadeoVisible[] parpadeos;
    MaterialPropertyBlock vacio;
    static readonly int Emision = Shader.PropertyToID("_EmissionColor");
    static readonly int EmisionGltf = Shader.PropertyToID("emissiveFactor");
    static readonly string[] SinTocar = { "TRAFFIC", "CARS", "WALKERS", "SIDEWALKS", "MedianStrips", "Ground" };
    float ambienteIntensidad, reflejos;
    Color ambienteColor;
    int estadoLuces = -1;
    float encendidoEmision = -1f, brilloAplicado = -1f;
    Material mezcla;
    Camera camara;
    float siguienteAmbiente;
    float horaVisual = -1f;
    Bloom bloom;
    UniversalRenderPipelineAsset urp;
    float distanciaOriginal;
    int cascadasOriginal;
    int faseSombras = -1;
    static readonly (string nombre, float hora)[] CielosPorDefecto =
        { ("Cloudymorning", 6f), ("CasualDay", 9f), ("CloudedSunGlow", 17f), ("CoriolisNight4k", 19.5f) };

    public float HoraVisual => horaVisual;
    public bool Noche => horaVisual >= 0f && EsDeNoche(horaVisual);
    public bool EsDeNoche(float h) => h >= 0f && (h >= horaAnochecer || h < horaAmanecer);
    public void Forzar(Estado nuevo) => estado = nuevo;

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
        foreach (var m in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            if (m.GetType().Name == "ModoNocheNestor") m.enabled = false;

        var todas = FindObjectsByType<Light>(FindObjectsInactive.Include);
        sol = RenderSettings.sun != null ? RenderSettings.sun : todas.FirstOrDefault(l => l.type == LightType.Directional);
        lucesCiudad.AddRange(todas.Where(l => l.type != LightType.Directional && l.enabled));
        foreach (var l in lucesCiudad) intensidadBase[l] = l.intensity;
        lucesVivas = new HashSet<Light>(FindObjectsByType<LucesVivas>(FindObjectsInactive.Include)
            .SelectMany(v => v.GetComponentsInChildren<Light>(true)));
        ambienteIntensidad = RenderSettings.ambientIntensity;
        ambienteColor = RenderSettings.ambientLight;
        reflejos = RenderSettings.reflectionIntensity;
        camara = Camera.main;

        if (cielos.Count == 0) CargarCielosPorDefecto();
        cielos = cielos.Where(c => c.cielo != null && c.cielo.HasProperty("_Tex")).OrderBy(c => c.hora).ToList();
        var shader = Shader.Find("Skybox/CubemapMezcla");
        if (cielos.Count > 0 && shader != null) mezcla = new Material(shader) { name = "Cielo_Mezcla" };

        PrepararEmisivos();
        PrepararBloom();
        animados = FindObjectsByType<AnimacionEdificio>(FindObjectsInactive.Include);
        foreach (var a in animados) if (a != null) a.enabled = false;
        parpadeos = FindObjectsByType<ParpadeoVisible>(FindObjectsInactive.Include);
        vacio = new MaterialPropertyBlock();

        urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null) { distanciaOriginal = urp.shadowDistance; cascadasOriginal = urp.shadowCascadeCount; }
    }

    void PrepararEmisivos()
    {
        var copias = new Dictionary<Material, Material>();
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include))
        {
            Transform raiz = r.transform.root;
            if (raiz == transform.root || SinTocar.Any(n => raiz.name.Contains(n))) continue;
            var mats = r.sharedMaterials;
            bool cambio = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                int propiedad = PropiedadEmision(m);
                if (propiedad == 0) continue;
                if (!copias.TryGetValue(m, out var copia))
                {
                    copia = new Material(m) { name = m.name + "_Ciclo" };
                    copias[m] = copia;
                    emisivos[copia] = (propiedad, m.GetColor(propiedad));
                }
                mats[i] = copia;
                cambio = true;
            }
            if (cambio) r.sharedMaterials = mats;
        }
    }

    static int PropiedadEmision(Material m)
    {
        if (m == null) return 0;
        if (m.HasProperty(Emision) && m.IsKeywordEnabled("_EMISSION") && m.GetColor(Emision).maxColorComponent > 0.01f) return Emision;
        if (m.HasProperty(EmisionGltf) && m.GetColor(EmisionGltf).maxColorComponent > 0.01f) return EmisionGltf;
        return 0;
    }

    void PrepararBloom()
    {
        var go = new GameObject("Volumen_CicloDia");
        go.transform.SetParent(transform, false);
        var volumen = go.AddComponent<Volume>();
        volumen.isGlobal = true;
        volumen.priority = 10f;
        var perfil = ScriptableObject.CreateInstance<VolumeProfile>();
        volumen.sharedProfile = perfil;
        bloom = perfil.Add<Bloom>(true);
        bloom.threshold.value = umbralBloom;
        bloom.scatter.value = 0.7f;
        bloom.intensity.value = bloomDia;
        bloom.highQualityFiltering.value = false;
    }

    void Update()
    {
        LeerTeclas();
        if (cliente == null) return;

        float objetivo = estado switch
        {
            Estado.Mediodia => horaMediodia,
            Estado.Atardecer => horaAtardecer,
            Estado.Noche => horaNoche,
            _ => cliente.HoraDecimal >= 0f ? cliente.HoraDecimal
                : cliente.modo == SimulationClient.ModoSimulacion.Dia ? cliente.horaInicio : -1f
        };
        if (objetivo < 0f) return;
        AvanzarHora(objetivo);
        Aplicar(horaVisual);
    }

    void LeerTeclas()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb[teclaMediodia].wasPressedThisFrame) estado = Estado.Mediodia;
        if (kb[teclaAtardecer].wasPressedThisFrame) estado = Estado.Atardecer;
        if (kb[teclaNoche].wasPressedThisFrame) estado = Estado.Noche;
        if (kb[teclaAutomatico].wasPressedThisFrame) estado = Estado.Automatico;
    }

    void AvanzarHora(float objetivo)
    {
        if (horaVisual < 0f) { horaVisual = objetivo; return; }
        float falta = Mathf.Repeat(objetivo - horaVisual, 24f);
        if (falta < 0.05f || falta > 23.9f) { horaVisual = objetivo; return; }
        float paso = Mathf.Max(falta, 2f) / segundosTransicion * Time.deltaTime;
        horaVisual = Mathf.Repeat(horaVisual + Mathf.Min(falta, paso), 24f);
    }

    void Aplicar(float h)
    {
        bool noche = EsDeNoche(h);
        float luzSolPrevia = noche ? 0f : Mathf.Clamp01(Mathf.Min(h - horaAmanecer, horaAnochecer - h) / 0.6f);
        Encendido(1f - luzSolPrevia);
        nivelLuces = 1f - luzSolPrevia;
        if (estadoLuces != (noche ? 1 : 0))
        {
            estadoLuces = noche ? 1 : 0;
            Animaciones(noche);
        }

        float t = Mathf.InverseLerp(horaAmanecer, horaAnochecer, h);
        float alto = noche ? 0f : Mathf.Sin(t * Mathf.PI);
        float dorado = 1f - Mathf.Clamp01(alto * 1.6f);
        float luzSol = noche ? 0f : Mathf.Clamp01(Mathf.Min(h - horaAmanecer, horaAnochecer - h) / 0.6f);
        float nocturno = 1f - luzSol;

        ActualizarCielo(h);
        if (bloom != null) bloom.intensity.value = Mathf.Lerp(bloomDia, bloomNoche, nocturno);

        float ambienteDia = Mathf.Lerp(ambienteAtardecer, 1f, alto);
        float luz = Mathf.Lerp(ambienteNoche, ambienteDia, luzSol);
        RenderSettings.ambientIntensity = ambienteIntensidad * luz;
        RenderSettings.ambientLight = ambienteColor * luz;
        RenderSettings.reflectionIntensity = reflejos * luz;

        Sombras(noche ? 2 : dorado > 0.5f ? 1 : 0);

        if (sol == null) return;
        if (noche)
        {
            sol.transform.rotation = Quaternion.Euler(60f, giroSol + 180f, 0f);
            sol.useColorTemperature = false;
            sol.color = colorLuna;
            sol.intensity = intensidadLuna;
            sol.shadows = LightShadows.None;
            return;
        }
        sol.transform.rotation = Quaternion.Euler(Mathf.Lerp(8f, 172f, t), giroSol, 0f);
        sol.useColorTemperature = true;
        sol.colorTemperature = Mathf.Lerp(temperaturaMediodia, temperaturaAtardecer, dorado);
        sol.color = Color.white;
        sol.intensity = Mathf.Max(intensidadLuna, Mathf.Lerp(intensidadAtardecer, intensidadMediodia, alto) * luzSol);
        sol.shadows = LightShadows.Soft;
        sol.shadowStrength = Mathf.Lerp(sombraMediodia, sombraAtardecer, dorado);
    }

    void Animaciones(bool noche)
    {
        foreach (var a in animados)
        {
            if (a == null) continue;
            a.enabled = noche;
            if (noche) continue;
            foreach (var r in a.GetComponentsInChildren<Renderer>())
            {
                r.SetPropertyBlock(vacio);
                for (int i = 0; i < r.sharedMaterials.Length; i++) r.SetPropertyBlock(vacio, i);
            }
        }
        foreach (var p in parpadeos)
        {
            if (p == null) continue;
            p.enabled = noche;
            if (!noche && p.TryGetComponent<Renderer>(out var r)) r.enabled = true;
        }
    }

    void LateUpdate()
    {
        if (nivelLuces < 0f) return;
        bool prendidas = nivelLuces > 0.001f;
        foreach (var l in lucesCiudad)
        {
            if (l == null) continue;
            if (l.enabled != prendidas) l.enabled = prendidas;
            if (!prendidas) continue;
            float baseLuz = lucesVivas.Contains(l) ? l.intensity : intensidadBase[l];
            l.intensity = baseLuz * nivelLuces;
        }
    }

    void Encendido(float nivel)
    {
        if (Mathf.Abs(nivel - encendidoEmision) < 0.01f && Mathf.Abs(brilloEdificiosNoche - brilloAplicado) < 0.01f) return;
        brilloAplicado = brilloEdificiosNoche;
        encendidoEmision = nivel;
        foreach (var kv in emisivos)
            if (kv.Key != null) kv.Key.SetColor(kv.Value.propiedad, kv.Value.color * (nivel * brilloEdificiosNoche));
    }

    void Sombras(int fase)
    {
        if (urp == null || fase == faseSombras) return;
        faseSombras = fase;
        urp.shadowDistance = fase == 1 ? distanciaSombraAtardecer : distanciaSombraMediodia;
        urp.shadowCascadeCount = fase == 0 ? cascadasOriginal : Mathf.Min(cascadasAtardecer, cascadasOriginal);
    }

    void OnDestroy()
    {
        if (urp != null && cascadasOriginal > 0)
        {
            urp.shadowDistance = distanciaOriginal;
            urp.shadowCascadeCount = cascadasOriginal;
        }
        foreach (var m in emisivos.Keys) if (m != null) Destroy(m);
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

    void OnGUI()
    {
        if (!mostrarEstado || horaVisual < 0f) return;
        bool noche = EsDeNoche(horaVisual);
        float t = Mathf.InverseLerp(horaAmanecer, horaAnochecer, horaVisual);
        bool dorado = !noche && Mathf.Sin(t * Mathf.PI) < 0.3125f;
        string fase = noche ? "Noche cyberpunk" : dorado ? (horaVisual < 12f ? "Amanecer" : "Atardecer dramático") : "Mediodía radiante";
        string modo = estado == Estado.Automatico ? "reloj de Mesa" : "forzado";
        GUI.Label(new Rect(10, Screen.height - 30, 560, 24),
            $"Iluminación: {fase} ({modo})   {teclaMediodia}/{teclaAtardecer}/{teclaNoche} forzar · {teclaAutomatico} automático");
    }
}
