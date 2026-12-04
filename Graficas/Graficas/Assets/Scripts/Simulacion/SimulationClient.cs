using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using System.Linq;

public class SimulationClient : MonoBehaviour
{
    [Header("Servidor")]
    public string urlServidor = "http://127.0.0.1:5000";
    public int stepsPerRequest = 10;
    public enum ModoSimulacion { Dia, Sandbox }
    public ModoSimulacion modo = ModoSimulacion.Dia;
    [Range(0, 23)] public int horaInicio = 7;
    public bool mostrarReloj = true;

    [Header("Agentes (solo modo Sandbox)")]
    [Range(0, 500)] public int carros = 100;
    [Range(0, 500)] public int motos = 0;
    [Range(0, 500)] public int peatones = 0;
    [Range(0, 10)] public int ambulancias = 1;
    [Range(0, 9)] public int combis = 2;
    public bool comunicacion = true;


    [Header("Lluvia y baches")]
    public GameObject lluviaPrefab;
    public float alturaLluvia = 14f;
    public GameObject bacheTemplate;
    public float alturaBache = 0.004f;
    [Range(0.05f, 1f)] public float aplanadoBache = 0.3f;
    [Range(0.3f, 1f)] public float coberturaBache = 1f;
    [Range(0.05f, 1f)] public float brilloBache = 0.3f;
    [Range(0f, 1f)] public float hundirBache = 0.5f;

    [Header("Reproducción")]
    public float secondsPerStep = 0.5f;
    public GameObject enfermeroTemplate;
    public float velocidadEnfermero = 0.9f;
    public float carHeight = 0f;
    public float sidewalkHeight = 0.1f;
    [Range(0.05f, 1f)] public float turnSmoothing = 0.35f;

    [Header("Modelos")]
    public GameObject[] carTemplates;
    public GameObject[] pedestrianTemplates;
    public GameObject ambulanceTemplate;
    public GameObject motoTemplate;
    public GameObject combiTemplate;
    public Vector3 rotacionMoto = Vector3.zero;
    public Transform agentsParent;
    public float fadeSeconds = 0.4f;
    public bool normalizarTamanos = true;
    public float alturaPeaton = 0.34f;
    public float largoAuto = 0.85f;
    public float largoAmbulancia = 0.95f;
    public float largoMoto = 0.5f;
    public float largoCombi = 1.1f;
    public float largoSedan = 0.92f;
    public float largoDeportivo = 0.95f;
    public bool lucesDeNoche = true;
    public Color colorFaros = new Color(1f, 0.92f, 0.75f);
    public Color colorCalaveras = new Color(1f, 0.08f, 0.05f);
    public float intensidadFaros = 6f;
    public float intensidadCalaveras = 3f;
    [Range(5f, 45f)] public float anguloMaxCarril = 30f;
    [Range(0f, 60f)] public float anguloEsperaGiro = 35f;
    [Range(0f, 0.5f)] public float suavizado = 0.15f;
    public Color colorDireccional = new Color(1f, 0.55f, 0f);
    public float intensidadDireccional = 4f;
    [Range(0f, 45f)] public float anguloRuedas = 30f;

    [Header("Semáforos")]
    public Transform[] semaforos;
    public Color verde = new Color(0.1f, 1f, 0.2f);
    public Color rojo = new Color(1f, 0.1f, 0.1f);
    public float intensidadEmision = 4f;
    public bool indicadoresVisibles = true;
    public float brilloLente = 2.5f;

    static readonly int[][] LightGroups =
    {
        new[] {5,7, 6,7}, new[] {7,8, 7,9}, new[] {8,12, 8,13}, new[] {4,13, 4,14}, new[] {9,14, 10,14},
        new[] {27,18, 28,18, 29,18}, new[] {5,19, 6,19}, new[] {4,20}, new[] {26,21, 26,22},
        new[] {27,44, 28,44, 29,44}, new[] {26,45, 26,46}, new[] {34,45, 34,46}, new[] {26,49, 26,50},
        new[] {31,49, 32,49, 33,49},
    };
    const int MapRows = 54;

    [Serializable] public class AgentData { public int id; public int x; public int y; public bool arrived; public bool broken; public string state; }
    [Serializable] public class CeldaData { public int x; public int y; }
    [Serializable] public class LightData { public int x; public int y; public bool green; }
    [Serializable] public class Frame { public int step; public AgentData[] cars; public AgentData[] pedestrians; public AgentData[] ambulances; public AgentData[] motorcycles; public AgentData[] combis; public LightData[] lights; public string mode; public int hour = -1; public int minute = -1; public int target_cars = -1; public bool raining; public int rain_left; public CeldaData[] potholes; }
    [Serializable] public class StepsResponse { public bool running; public Frame[] frames; }
    [Serializable] public class StartResponse { public bool running; public Frame frame; }


    class View
    {
        public GameObject go;
        public string kind;
        public bool averiado;
        public Vector3 from, forward, lateral, eje;
        public Quaternion rotFrom, rotTo;
        public bool vehiculo, quieto = true, entrada, salida, enCarril;
        public Vector3 m0, m1, carril;
        public Vector2Int celda, previa;
        public bool conCelda, estacionado;
        public GameObject luces;
        public Renderer[] dirIzq, dirDer;
        public int direccional, paso, pasos = 1;
        public Vector3 velocidad, posIdeal;
        public Quaternion rotIdeal;
        public WheelSpinner ruedas;
        public PedestrianAnimator peaton;
        public string estado;
        public GameObject enfermero;
        public string estadoAmb;
    }

    readonly Queue<Frame> pending = new Queue<Frame>();
    readonly Dictionary<string, View> views = new Dictionary<string, View>();
    readonly HashSet<string> finished = new HashSet<string>();
    readonly Dictionary<string, List<Vector2Int>> futuro = new Dictionary<string, List<Vector2Int>>();
    public int pasosAnticipacion = 12;
    readonly HashSet<Vector2Int> celdasVehiculos = new HashSet<Vector2Int>();
    readonly HashSet<Vector2Int> celdasSemaforo = new HashSet<Vector2Int>();
    public float desplazamientoMoto = 0.45f;
    readonly Dictionary<Vector2Int, int> cellToLight = new Dictionary<Vector2Int, int>();
    Renderer[][] lightRenderers;
    readonly List<Renderer>[] indicators = new List<Renderer>[LightGroups.Length];
    class Lamp { public Renderer red, yellow, green; }
    List<Lamp>[] lamps;
    Renderer[][] pedRenderers;
    static readonly int[] BaseIds = { Shader.PropertyToID("baseColorFactor"), Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color") };
    static readonly int[] EmisIds = { Shader.PropertyToID("emissiveFactor"), Shader.PropertyToID("_EmissionColor") };
    MaterialPropertyBlock block;
    bool running = true;
    bool requesting;
    public int CurrentStep { get; private set; }
    public bool Lloviendo { get; private set; }
    public int PasosLluvia { get; private set; }
    public int Hora { get; private set; } = -1;
    public int Minuto { get; private set; } = -1;
    public int AutosObjetivo { get; private set; } = -1;
    public float HoraDecimal => Hora < 0 ? -1f : Hora + Minuto / 60f;

    void Start()
    {
        if (agentsParent == null) agentsParent = transform;
        if (motoTemplate != null && motoTemplate.scene.IsValid()) motoTemplate.SetActive(false);
        if (combiTemplate == null && ambulanceTemplate != null && ambulanceTemplate.transform.parent != null)
        {
            var c = ambulanceTemplate.transform.parent.Find("Combi");
            if (c != null) combiTemplate = c.gameObject;
        }
        block = new MaterialPropertyBlock();

        for (int g = 0; g < LightGroups.Length; g++)
            for (int i = 0; i < LightGroups[g].Length; i += 2)
                cellToLight[new Vector2Int(LightGroups[g][i] - 1, MapRows - LightGroups[g][i + 1])] = g;

        lightRenderers = new Renderer[semaforos != null ? semaforos.Length : 0][];
        pedRenderers = new Renderer[lightRenderers.Length][];
        for (int i = 0; i < lightRenderers.Length; i++)
        {
            var list = new List<Renderer>();
            var peds = new List<Renderer>();
            if (semaforos[i] != null)
                foreach (var r in semaforos[i].GetComponentsInChildren<Renderer>(true))
                {
                    if (r.name.StartsWith("Light_Color")) list.Add(r);
                    else if (r.name.StartsWith("Pedestrian_Ligh")) peds.Add(r);
                }
            lightRenderers[i] = list.ToArray();
            pedRenderers[i] = peds.ToArray();
        }
        CreateLenses();

        if (indicadoresVisibles) CreateIndicators();

        var cam = Camera.main;
        if (cam != null && cam.GetComponent<CamaraSeguimiento>() == null)
            cam.gameObject.AddComponent<CamaraSeguimiento>().simulacion = this;

        StartCoroutine(Play());
    }

    void CreateIndicators()
    {
        var root = new GameObject("Indicadores_Semaforos").transform;
        root.SetParent(transform, false);
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) unlit = Shader.Find("Unlit/Color");

        for (int g = 0; g < LightGroups.Length; g++)
        {
            indicators[g] = new List<Renderer>();

            for (int i = 0; i < LightGroups[g].Length; i += 2)
            {
                var cell = new Vector2Int(LightGroups[g][i] - 1, MapRows - LightGroups[g][i + 1]);
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(quad.GetComponent<Collider>());
                quad.name = $"Luz_{g + 1}_{cell.x}_{cell.y}";
                quad.transform.SetParent(root, false);
                quad.transform.position = ToWorld(cell.x, cell.y, 0.02f);
                quad.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                quad.transform.localScale = new Vector3(0.8f, 0.8f, 1f);
                SetupIndicator(quad, unlit, g);
            }

        }
    }

    void CreateLenses()
    {
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        if (unlit == null) unlit = Shader.Find("Unlit/Color");
        lamps = new List<Lamp>[lightRenderers.Length];
        for (int g = 0; g < lightRenderers.Length; g++)
        {
            lamps[g] = new List<Lamp>();
            foreach (var r in lightRenderers[g])
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                float rad = mb.extents.y;
                float a = mb.min.x + rad, b = mb.max.x - rad;
                float gx = Mathf.Abs(a) < Mathf.Abs(b) ? a : b;
                float rx = gx == a ? b : a;
                float y = mb.center.y, z = mb.center.z, th = mb.size.z;
                lamps[g].Add(new Lamp
                {
                    green = Lens(r.transform, new Vector3(gx, y, z), rad, th, unlit, "Lente_Verde"),
                    yellow = Lens(r.transform, new Vector3((gx + rx) * 0.5f, y, z), rad, th, unlit, "Lente_Amarillo"),
                    red = Lens(r.transform, new Vector3(rx, y, z), rad, th, unlit, "Lente_Rojo"),
                });
                SetColors(r, new Color(0.15f, 0.15f, 0.15f), Color.black);
            }
        }
    }

    Renderer Lens(Transform parent, Vector3 local, float rad, float thick, Shader shader, string name)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = local;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = new Vector3(rad * 2.05f, rad * 2.05f, Mathf.Max(thick * 1.6f, rad * 0.4f));
        var r = go.GetComponent<Renderer>();
        if (shader != null) r.material = new Material(shader);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    void SetColors(Renderer r, Color baseColor, Color emission)
    {
        r.GetPropertyBlock(block);
        foreach (int id in BaseIds) block.SetColor(id, baseColor);
        foreach (int id in EmisIds) block.SetColor(id, emission);
        r.SetPropertyBlock(block);
    }

    void SetupIndicator(GameObject go, Shader shader, int g)
    {
        var r = go.GetComponent<Renderer>();
        if (shader != null) r.material = new Material(shader);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        indicators[g].Add(r);
    }

    public static Vector3 ToWorld(int x, int y, float h) => new Vector3(x + 0.5f, h, y + 0.5f);

    IEnumerator Play()
    {
        float t = 1f;
        while (running || pending.Count > 0 || t < 1f)
        {
            if (pending.Count < stepsPerRequest && running && !requesting)
                StartCoroutine(Request());

            if (t >= 1f)
            {
                Interpolate(1f);
                if (pending.Count == 0) { t = 1f; yield return null; continue; }
                Apply(pending.Dequeue());
                t = Mathf.Min(t - 1f, 0.5f);
            }
            Interpolate(t);
            yield return null;
            t += Time.deltaTime / Mathf.Max(0.01f, secondsPerStep);
        }
        Debug.Log($"Simulación terminada en el paso {CurrentStep}.");
    }

    bool conectado, avisoEspera, iniciado;

    string Modo => modo == ModoSimulacion.Dia ? "day" : "sandbox";

    IEnumerator Request()
    {
        requesting = true;
        if (modo == ModoSimulacion.Dia) iniciado = true;
        string url = iniciado
            ? $"{urlServidor}/steps?n={stepsPerRequest}&mode={Modo}&start_hour={horaInicio}"
            : $"{urlServidor}/start?mode={Modo}&start_hour={horaInicio}&cars={carros}&motorcycles={motos}" +
              $"&pedestrians={peatones}&ambulances={ambulancias}&combis={combis}&communication={(comunicacion ? "true" : "false")}";
        using (var req = UnityWebRequest.Get(url))
        {
            yield return req.SendWebRequest();
            if (req.result == UnityWebRequest.Result.ConnectionError && !conectado)
            {
                if (!avisoEspera) Debug.Log("Esperando a que arranque el servidor de Mesa...");
                avisoEspera = true;
                yield return new WaitForSeconds(1f);
            }
            else if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"Servidor de simulación ({urlServidor}): {req.error} {req.downloadHandler?.text}");
                iniciado = true;
                yield return new WaitForSeconds(1f);
            }
            else if (!iniciado)
            {
                Debug.Log("Conectado al servidor de Mesa.");
                conectado = iniciado = true;
                var data = JsonUtility.FromJson<StartResponse>(req.downloadHandler.text);
                running = data.running;
                if (data.frame != null) pending.Enqueue(data.frame);
            }
            else
            {
                if (!conectado) Debug.Log("Conectado al servidor de Mesa.");
                conectado = true;
                var data = JsonUtility.FromJson<StepsResponse>(req.downloadHandler.text);
                running = data.running;
                foreach (var f in data.frames) pending.Enqueue(f);
            }
        }
        requesting = false;
    }

    void Apply(Frame f)
    {
        CurrentStep = f.step;
        Hora = f.hour; Minuto = f.minute; AutosObjetivo = f.target_cars;
        PasosLluvia = f.rain_left;
        if (f.raining != Lloviendo || !lluviaAplicada) CambiarLluvia(f.raining);
        ActualizarBaches(f.potholes);
        futuro.Clear();
        int i = 0;
        foreach (var n in pending)
        {
            if (i++ >= pasosAnticipacion) break;
            Guardar("car", n.cars); Guardar("amb", n.ambulances); Guardar("moto", n.motorcycles); Guardar("combi", n.combis);
        }
        celdasVehiculos.Clear();
        foreach (var arr in new[] { f.cars, f.ambulances, f.combis })
            if (arr != null) foreach (var a in arr) celdasVehiculos.Add(new Vector2Int(a.x, a.y));

        Sync("car", f.cars, carTemplates, carHeight);
        Sync("amb", f.ambulances, ambulanceTemplate ? new[] { ambulanceTemplate } : null, carHeight);
        Sync("moto", f.motorcycles, motoTemplate ? new[] { motoTemplate } : null, carHeight);
        Sync("combi", f.combis, combiTemplate ? new[] { combiTemplate } : null, carHeight);
        Sync("ped", f.pedestrians, pedestrianTemplates, sidewalkHeight);

        celdasSemaforo.Clear();
        if (f.lights != null)
            foreach (var l in f.lights)
                celdasSemaforo.Add(new Vector2Int(l.x, l.y));
        if (f.lights != null)
            foreach (var l in f.lights)
                if (cellToLight.TryGetValue(new Vector2Int(l.x, l.y), out int g))
                    SetLight(g, l.green);
    }

    void Guardar(string kind, AgentData[] agents)
    {
        if (agents == null) return;
        foreach (var a in agents)
        {
            string key = kind + a.id;
            var celda = new Vector2Int(a.x, a.y);
            if (!futuro.TryGetValue(key, out var lista)) futuro[key] = lista = new List<Vector2Int>();
            lista.Add(celda);
        }
    }

    void SetLight(int g, bool green)
    {
        Color c = green ? verde : rojo;
        if (indicators[g] != null)
            foreach (var r in indicators[g]) r.material.color = c;

        var s = semaforos != null && g < semaforos.Length && semaforos[g] ? semaforos[g].GetComponent<SemaforoMesa>() : null;
        if (s != null) s.SetGreen(green);

        if (lamps != null && g < lamps.Length)
            foreach (var l in lamps[g])
            {
                l.green.material.color = green ? verde * brilloLente : verde * 0.12f;
                l.red.material.color = green ? rojo * 0.12f : rojo * brilloLente;
                l.yellow.material.color = new Color(0.12f, 0.09f, 0.02f);
            }

        if (pedRenderers != null && g < pedRenderers.Length)
            foreach (var r in pedRenderers[g])
                SetColors(r, green ? new Color(0.3f, 0.3f, 0.3f) : Color.white, green ? Color.black : Color.white * 1.5f);
    }

    void Sync(string kind, AgentData[] agents, GameObject[] templates, float h)
    {
        if (agents == null || templates == null || templates.Length == 0) return;
        var vistos = new HashSet<string>();
        foreach (var a in agents)
        {
            string key = kind + a.id;
            vistos.Add(key);
            if (finished.Contains(key)) continue;
            bool done = ((kind == "car" || kind == "moto" || kind == "combi") && a.arrived) || (kind == "ped" && (a.state == "arrived" || a.state == "attended"));
            float y = kind == "ped" && a.state == "crossing" ? carHeight : h;
            Vector3 target = ToWorld(a.x, a.y, y);
            if (!views.TryGetValue(key, out var v))
            {
                if (done) { finished.Add(key); continue; }
                var template = templates[Mathf.Abs(a.id) % templates.Length];
                if (template == null) continue;
                GameObject go;
                if (kind == "moto" || kind == "combi")
                {
                    go = new GameObject($"{(kind == "moto" ? "Moto" : "Combi")}_{a.id}");
                    go.transform.SetParent(agentsParent, false);
                    go.transform.position = target;
                    var modelo = Instantiate(template, go.transform);
                    modelo.transform.localPosition = Vector3.zero;
                    modelo.transform.rotation = (kind == "moto" ? Quaternion.Euler(rotacionMoto) : Quaternion.identity) * template.transform.rotation;
                    modelo.SetActive(true);
                }
                else
                {
                    go = Instantiate(template, target, Quaternion.identity, agentsParent);
                    go.name = $"{template.name}_{a.id}";
                }
                go.SetActive(true);
                if (normalizarTamanos) Normalize(go, kind, template.name);
                if (kind == "moto" || kind == "combi") ApoyarEnSuelo(go, target.y);
                else if (kind != "ped") Centrar(go);
                GameObject luces = null;
                Renderer[] izq = null, der = null;
                if (kind != "ped") PrepararVehiculo(go, kind, out luces, out izq, out der);
                if (kind != "ped")
                {
                    futuro.TryGetValue(key, out var inicial);
                    var celdaInicial = new Vector2Int(a.x, a.y);
                    Vector3 rumbo = Rumbo(celdaInicial, celdaInicial, Proxima(celdaInicial, inicial), Vector3.zero);
                    if (rumbo.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(rumbo);
                }
                v = new View { go = go, kind = kind, from = target, rotFrom = go.transform.rotation, rotTo = go.transform.rotation, vehiculo = kind != "ped", luces = luces, dirIzq = izq, dirDer = der, posIdeal = go.transform.position, rotIdeal = go.transform.rotation };
                v.ruedas = go.GetComponentInChildren<WheelSpinner>();
                if (v.ruedas != null) v.ruedas.referencia = go.transform;
                views[key] = v;
            }
            if (kind == "amb")
            {
                v.estacionado = a.state == "idle" || a.state == "assisting";
                EstadoAmbulancia(v, a.state);
            }
            v.averiado = a.broken;
            var celda = new Vector2Int(a.x, a.y);
            if (kind == "moto" && celdasVehiculos.Contains(celda)) target += LadoMoto(celda, v) * desplazamientoMoto;
            if (kind == "ped")
            {
                Plan(v, target);
                EstadoPeaton(v, a.state);
            }
            else
            {
                futuro.TryGetValue(key, out var fut);
                Trazar(v, celda, target, fut);
            }

            if (done)
            {
                finished.Add(key);
                views.Remove(key);
                if (kind == "ped" && a.state == "attended")
                    StartCoroutine(FadeOut(v.go, 0.15f));
                else
                {
                    v.go.transform.position = target;
                    if (v.luces != null) v.luces.SetActive(false);
                    Encender(v.dirIzq, false); Encender(v.dirDer, false);
                    StartCoroutine(FadeOut(v.go));
                }
            }
        }

        foreach (var key in views.Where(kv => kv.Value.kind == kind && !vistos.Contains(kv.Key)).Select(kv => kv.Key).ToList())
        {
            var v = views[key];
            views.Remove(key);
            finished.Add(key);
            if (v.go == null) continue;
            if (v.luces != null) v.luces.SetActive(false);
            Encender(v.dirIzq, false); Encender(v.dirDer, false);
            StartCoroutine(FadeOut(v.go));
        }
    }

    void Trazar(View v, Vector2Int celda, Vector3 target, List<Vector2Int> fut)
    {
        if (!v.conCelda) { v.celda = v.previa = celda; v.conCelda = true; }
        bool cambio = celda != v.celda;
        if (cambio) { v.previa = v.celda; v.celda = celda; }

        Vector3 actual = v.rotIdeal * Vector3.forward; actual.y = 0f;
        actual = actual.sqrMagnitude > 1e-4f ? actual.normalized : Vector3.forward;
        Vector3 llegada = v.previa != celda ? Direccion(v.previa, celda) : actual;
        v.direccional = Senal(celda, fut, llegada);

        if (!cambio && !v.quieto && v.paso + 1 < v.pasos)
        {
            v.paso++;
            return;
        }

        Vector3 inicio = v.posIdeal;
        Vector3 d = target - inicio; d.y = 0f;
        bool seMueve = cambio || d.sqrMagnitude > 0.09f;
        int espera = 0;
        if (fut != null) while (espera < fut.Count && fut[espera] == celda) espera++;
        bool sigueLuego = fut != null && espera < fut.Count;

        v.from = inicio;
        v.forward = target - inicio;
        v.lateral = Vector3.zero;
        v.rotFrom = v.rotIdeal;
        v.paso = 0;
        v.pasos = seMueve && sigueLuego && espera >= 1 && espera <= 2 ? 1 + espera : 1;
        v.entrada = v.quieto;
        v.salida = v.pasos == 1 && espera > 0;
        v.enCarril = false;

        if (!seMueve)
        {
            v.quieto = true;
            Vector3 rumbo = actual;
            bool enCarril = MapaCiudad.Carril(celda, out var carril) && !Libre(v.previa, celda, null, carril, actual);
            if (enCarril) rumbo = carril;
            var prox = Proxima(celda, fut);
            if (v.direccional != 0 && celdasSemaforo.Contains(celda) && prox.HasValue &&
                Mathf.Abs(Vector3.Dot(Direccion(celda, prox.Value), llegada)) < 0.3f)
            {
                Vector3 frente = enCarril ? carril : llegada;
                Vector3 derecha = Vector3.Cross(Vector3.up, frente);
                rumbo = Quaternion.AngleAxis(v.direccional * anguloEsperaGiro, Vector3.up) * frente;
                v.forward = target + frente * 0.2f + derecha * (v.direccional * 0.1f) - inicio;
            }
            v.rotTo = Quaternion.LookRotation(rumbo);
            v.m0 = v.m1 = Vector3.zero;
            return;
        }

        v.quieto = false;
        Vector3 fin = Rumbo(v.previa, celda, Proxima(celda, fut), actual);
        if (fin.sqrMagnitude < 1e-4f) fin = d.normalized;
        float largo = d.magnitude;
        v.m0 = Vector3.Dot(actual, d) < -0.1f * largo ? d : actual * largo;
        v.m1 = fin * largo;
        v.rotTo = Quaternion.LookRotation(fin);
        v.enCarril = MapaCiudad.Carril(v.previa, out var c0) && MapaCiudad.MismoCarril(celda, c0)
            && !Libre(v.previa, celda, Proxima(celda, fut), c0, actual);
        v.carril = c0;
    }

    static int Senal(Vector2Int celda, List<Vector2Int> fut, Vector3 referencia)
    {
        if (fut == null || referencia.sqrMagnitude < 1e-4f) return 0;
        Vector2Int desde = celda;
        int movimientos = 0;
        foreach (var c in fut)
        {
            if (c == desde) continue;
            Vector3 dir = Direccion(desde, c);
            if (Vector3.Dot(dir, referencia) < 0.8f)
            {
                float lado = Vector3.Cross(referencia, dir).y;
                return Mathf.Abs(lado) > 0.3f ? (int)Mathf.Sign(lado) : 0;
            }
            desde = c;
            referencia = dir;
            if (++movimientos >= 2) break;
        }
        return 0;
    }

    Vector3 Rumbo(Vector2Int previa, Vector2Int celda, Vector2Int? proxima, Vector3 actual)
    {
        Vector3 c = ToWorld(celda.x, celda.y, 0f);
        Vector3 entra = previa != celda ? (c - ToWorld(previa.x, previa.y, 0f)).normalized : Vector3.zero;
        Vector3 sale = proxima.HasValue ? (ToWorld(proxima.Value.x, proxima.Value.y, 0f) - c).normalized : Vector3.zero;
        Vector3 r = entra + sale;
        if (r.sqrMagnitude < 1e-3f) r = sale.sqrMagnitude > 0f ? sale : entra;
        if (MapaCiudad.Carril(celda, out var carril))
        {
            if (r.sqrMagnitude < 1e-3f) return carril;
            if (!Libre(previa, celda, proxima, carril, actual)) r = Limitar(r, carril, anguloMaxCarril);
        }
        return r.sqrMagnitude > 1e-4f ? r.normalized : Vector3.zero;
    }

    static bool Libre(Vector2Int previa, Vector2Int celda, Vector2Int? proxima, Vector3 carril, Vector3 actual)
    {
        if (proxima.HasValue && proxima.Value != celda)
        {
            Vector3 sale = Direccion(celda, proxima.Value);
            if (Mathf.Abs(Vector3.Dot(sale, carril)) < 0.3f && !MapaCiudad.MismoCarril(proxima.Value, carril)) return true;
        }
        if (previa != celda)
        {
            Vector3 entra = Direccion(previa, celda);
            if (Mathf.Abs(Vector3.Dot(entra, carril)) < 0.3f &&
                (!MapaCiudad.MismoCarril(previa, carril) || Mathf.Abs(Vector3.Dot(actual, carril)) < 0.5f)) return true;
        }
        return false;
    }

    static Vector3 Limitar(Vector3 r, Vector3 carril, float maximo)
    {
        float angulo = Vector3.SignedAngle(carril, r, Vector3.up);
        return Quaternion.AngleAxis(Mathf.Clamp(angulo, -maximo, maximo), Vector3.up) * carril;
    }

    static Vector2Int? Proxima(Vector2Int celda, List<Vector2Int> fut)
    {
        if (fut != null)
            foreach (var c in fut)
                if (c != celda) return c;
        return null;
    }

    static Vector3 Direccion(Vector2Int a, Vector2Int b) => new Vector3(b.x - a.x, 0f, b.y - a.y).normalized;

    static Vector3 LadoMoto(Vector2Int celda, View v)
    {
        Vector3 carril;
        if (!MapaCiudad.Carril(celda, out carril))
        {
            carril = v.go.transform.forward; carril.y = 0f;
            if (carril.sqrMagnitude < 1e-4f) return Vector3.zero;
            carril.Normalize();
        }
        Vector3 derecha = Vector3.Cross(Vector3.up, carril);
        var vecina = celda + new Vector2Int(Mathf.RoundToInt(derecha.x), Mathf.RoundToInt(derecha.z));
        return MapaCiudad.MismoCarril(vecina, carril) ? derecha : -derecha;
    }

    static Vector3 Hermite(Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1, float u, out Vector3 tangente)
    {
        float u2 = u * u, u3 = u2 * u;
        tangente = (6f * u2 - 6f * u) * p0 + (3f * u2 - 4f * u + 1f) * m0 + (6f * u - 6f * u2) * p1 + (3f * u2 - 2f * u) * m1;
        return (2f * u3 - 3f * u2 + 1f) * p0 + (u3 - 2f * u2 + u) * m0 + (3f * u2 - 2f * u3) * p1 + (u3 - u2) * m1;
    }

    void Normalize(GameObject go, string kind, string modelo = "")
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        float medida = kind == "ped" ? b.size.y : Mathf.Max(b.size.x, b.size.z);
        float objetivo = kind == "ped" ? alturaPeaton : kind == "amb" ? largoAmbulancia : kind == "moto" ? largoMoto : kind == "combi" ? largoCombi : LargoAuto(modelo);
        if (medida > 1e-4f) go.transform.localScale *= objetivo / medida;
    }

    float LargoAuto(string modelo)
    {
        string n = modelo.ToLowerInvariant();
        if (n.Contains("lambo") || n.Contains("aventador")) return largoDeportivo;
        if (n.Contains("sedan")) return largoSedan;
        return largoAuto;
    }

    void PrepararVehiculo(GameObject go, string kind, out GameObject luces, out Renderer[] izq, out Renderer[] der)
    {
        luces = null; izq = der = null;
        var ws = go.GetComponentInChildren<WheelSpinner>();
        if (ws == null || ws.wheels == null || ws.wheels.Length == 0)
        {
            var ruedas = go.GetComponentsInChildren<Transform>(true)
                .Where(t => { string n = t.name.ToLowerInvariant(); return n.Contains("wheel") || n.Contains("rueda") || n.Contains("llanta") || n.Contains("tire"); })
                .Where(t => t.GetComponentInChildren<Renderer>() != null)
                .ToArray();
            if (ruedas.Length > 0)
            {
                if (ws == null) ws = go.AddComponent<WheelSpinner>();
                ws.wheels = ruedas;
                ws.CacheWheels();
            }
        }

        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var x in rs) b.Encapsulate(x.bounds);
        Transform tr = go.transform;
        Vector3 min = tr.InverseTransformPoint(b.min), max = tr.InverseTransformPoint(b.max);
        Vector3 lo = Vector3.Min(min, max), hi = Vector3.Max(min, max), size = hi - lo;
        bool moto = kind == "moto";
        float alto = lo.y + size.y * (moto ? 0.55f : 0.42f);
        Vector3 Punto(float lado, bool frente) =>
            new Vector3(lo.x + size.x * (0.5f + lado), alto, frente ? hi.z + size.z * 0.005f : lo.z - size.z * 0.005f);
        Quaternion haciaFrente = Quaternion.Euler(0f, 180f, 0f);

        if (lucesDeNoche)
        {
            var grupo = new GameObject("Luces_Vehiculo").transform;
            grupo.SetParent(tr, false);
            Vector2 tam = new Vector2(size.x * (moto ? 0.25f : 0.16f), size.y * 0.09f);
            foreach (float lado in moto ? new[] { 0f } : new[] { -0.3f, 0.3f })
            {
                Foco(grupo, Punto(lado, true), haciaFrente, tam, colorFaros * intensidadFaros);
                Foco(grupo, Punto(lado, false), Quaternion.identity, tam, colorCalaveras * intensidadCalaveras);
            }
            grupo.gameObject.SetActive(EsDeNoche());
            luces = grupo.gameObject;
        }

        var direccionales = new GameObject("Direccionales").transform;
        direccionales.SetParent(tr, false);
        float esquina = moto ? 0.35f : 0.44f;
        Vector2 tamDir = new Vector2(size.x * (moto ? 0.12f : 0.08f), size.y * 0.07f);
        Color ambar = colorDireccional * intensidadDireccional;
        izq = new[] { Foco(direccionales, Punto(-esquina, true), haciaFrente, tamDir, ambar), Foco(direccionales, Punto(-esquina, false), Quaternion.identity, tamDir, ambar) };
        der = new[] { Foco(direccionales, Punto(esquina, true), haciaFrente, tamDir, ambar), Foco(direccionales, Punto(esquina, false), Quaternion.identity, tamDir, ambar) };
        Encender(izq, false); Encender(der, false);
    }

    static void Encender(Renderer[] focos, bool encendido)
    {
        if (focos == null) return;
        foreach (var f in focos) if (f != null && f.enabled != encendido) f.enabled = encendido;
    }

    void Centrar(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0 || go.transform.childCount == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        Vector3 delta = go.transform.position - b.center;
        delta.y = 0f;
        foreach (Transform hijo in go.transform) hijo.position += delta;
    }

    Renderer Foco(Transform padre, Vector3 pos, Quaternion rot, Vector2 tam, Color color)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Foco";
        q.transform.SetParent(padre, false);
        q.transform.localPosition = pos;
        q.transform.localRotation = rot;
        q.transform.localScale = new Vector3(tam.x, tam.y, 1f);
        var r = q.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.sharedMaterial = MaterialFoco(color);
        return r;
    }

    readonly Dictionary<Color, Material> materialesFoco = new Dictionary<Color, Material>();
    CicloDia ciclo;

    Material MaterialFoco(Color color)
    {
        if (materialesFoco.TryGetValue(color, out var m)) return m;
        var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        m = new Material(shader) { name = "Foco_Vehiculo" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        m.color = color;
        materialesFoco[color] = m;
        return m;
    }

    bool EsDeNoche()
    {
        if (ciclo == null) ciclo = GetComponent<CicloDia>();
        float h = HoraDecimal;
        return ciclo != null ? ciclo.Noche : h >= 0f && (h >= 19f || h < 6.5f);
    }

    void Update()
    {
        bool noche = EsDeNoche();
        bool parpadeo = Mathf.Repeat(Time.time, 0.8f) < 0.45f;
        foreach (var v in views.Values)
        {
            if (!v.vehiculo) continue;
            bool prendidas = noche && !v.estacionado;
            if (v.luces != null && v.luces.activeSelf != prendidas) v.luces.SetActive(prendidas);
            Encender(v.dirIzq, parpadeo && !v.estacionado && (v.averiado || v.direccional < 0));
            Encender(v.dirDer, parpadeo && !v.estacionado && (v.averiado || v.direccional > 0));
        }
    }

    void OnGUI()
    {
        if (!mostrarReloj || Hora < 0) return;
        var estilo = new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
        GUI.Box(new Rect(Screen.width - 110, 10, 100, 40), $"{Hora:00}:{Minuto:00}", estilo);
    }

    bool lluviaAplicada;
    GameObject lluvia;
    readonly Dictionary<Vector2Int, GameObject> baches = new Dictionary<Vector2Int, GameObject>();
    Transform grupoBaches;

    void CambiarLluvia(bool lloviendo)
    {
        Lloviendo = lloviendo;
        lluviaAplicada = true;
        if (lluvia == null && lloviendo && lluviaPrefab != null) lluvia = CrearLluvia();
        if (lluvia != null && lluvia.activeSelf != lloviendo) lluvia.SetActive(lloviendo);
    }

    void ActualizarBaches(CeldaData[] celdas)
    {
        if (celdas == null) return;
        var nuevas = new HashSet<Vector2Int>(celdas.Select(c => new Vector2Int(c.x, c.y)));
        foreach (var c in baches.Keys.Where(c => !nuevas.Contains(c)).ToList())
        {
            if (baches[c] != null) Destroy(baches[c]);
            baches.Remove(c);
        }
        var molde = MoldeBache();
        if (molde == null) return;
        foreach (var c in nuevas)
        {
            if (baches.ContainsKey(c)) continue;
            if (grupoBaches == null) grupoBaches = new GameObject("Baches").transform;
            var rnd = new System.Random(c.x * 7919 + c.y * 104729);
            Vector3 pos = ToWorld(c.x, c.y, carHeight + alturaBache - altoBache * hundirBache);
            var b = Instantiate(molde, pos, Quaternion.Euler(0f, rnd.Next(4) * 90f, 0f), grupoBaches);
            b.name = $"Bache_{c.x}_{c.y}";
            b.SetActive(true);
            baches[c] = b;
        }
    }

    GameObject moldeBache;
    float altoBache;

    GameObject MoldeBache()
    {
        if (moldeBache != null || bacheTemplate == null) return moldeBache;
        var modelo = Instantiate(bacheTemplate);
        modelo.SetActive(true);
        var rs = modelo.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Destroy(modelo); return null; }
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        foreach (var r in rs)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                var m = new Material(mats[i]) { name = mats[i].name + "_Oscuro" };
                foreach (var prop in new[] { "baseColorFactor", "_BaseColor", "_Color" })
                    if (m.HasProperty(prop)) m.SetColor(prop, m.GetColor(prop) * new Color(brilloBache, brilloBache, brilloBache, 1f));
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        var molde = new GameObject("Molde_Bache");
        molde.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
        modelo.transform.SetParent(molde.transform, true);
        float sx = coberturaBache / Mathf.Max(0.001f, b.size.x), sz = coberturaBache / Mathf.Max(0.001f, b.size.z);
        molde.transform.localScale = new Vector3(sx, Mathf.Min(sx, sz) * aplanadoBache, sz);
        altoBache = b.size.y * Mathf.Min(sx, sz) * aplanadoBache;
        molde.transform.position = Vector3.zero;
        molde.SetActive(false);
        return moldeBache = molde;
    }

    GameObject CrearLluvia()
    {
        var centro = new Vector3(MapaCiudad.Columnas * 0.5f, carHeight + alturaLluvia, MapaCiudad.Renglones * 0.5f);
        var go = Instantiate(lluviaPrefab, centro, lluviaPrefab.transform.rotation);
        go.name = "Lluvia";
        if (go.TryGetComponent<ParticleSystem>(out var gotas))
        {
            var forma = gotas.shape;
            forma.scale = new Vector3(MapaCiudad.Columnas + 4f, MapaCiudad.Renglones + 4f, forma.scale.z);
            var main = gotas.main;
            main.startLifetime = alturaLluvia / Mathf.Max(0.1f, main.startSpeed.constant) * 1.3f;
        }
        var piso = go.transform.Find("Piso");
        if (piso != null) piso.position = new Vector3(piso.position.x, carHeight, piso.position.z);
        return go;
    }

    void ApoyarEnSuelo(GameObject go, float suelo)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0 || go.transform.childCount == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        Transform modelo = go.transform.GetChild(0);
        Vector3 centro = new Vector3(b.center.x, b.min.y, b.center.z);
        modelo.position += new Vector3(go.transform.position.x, suelo, go.transform.position.z) - centro;
    }

    public List<GameObject> ActiveAgents(string kind)
    {
        var list = new List<GameObject>();
        foreach (var kv in views)
            if (kv.Key.StartsWith(kind) && kv.Value.go != null && kv.Value.go.activeInHierarchy)
                list.Add(kv.Value.go);
        list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
        return list;
    }

    void EstadoPeaton(View v, string estado)
    {
        if (v.estado == estado) return;
        if (v.peaton == null) v.peaton = v.go.GetComponent<PedestrianAnimator>();
        string antes = v.estado;
        v.estado = estado;
        if (v.peaton != null) v.peaton.SetHerido(estado == "emergency" || estado == "being_assisted");
        if (estado == "riding") StartCoroutine(Subir(v));
        else if (antes == "riding")
        {
            Mostrar(v.go, true);
            if (v.peaton != null) v.peaton.PlayExitCar();
        }
    }

    IEnumerator Subir(View v)
    {
        float duracion = 0.3f;
        if (v.peaton != null)
        {
            v.peaton.PlayEnterCar();
            duracion = Mathf.Max(duracion, v.peaton.DuracionSubir);
        }
        yield return new WaitForSeconds(duracion);
        if (v.go != null && v.estado == "riding") Mostrar(v.go, false);
    }

    void EstadoAmbulancia(View amb, string estado)
    {
        if (amb.estadoAmb == estado) return;
        string antes = amb.estadoAmb;
        amb.estadoAmb = estado;
        if (estado == "assisting" && amb.enfermero == null) StartCoroutine(BajarEnfermero(amb));
        else if (antes == "assisting" && amb.enfermero != null) StartCoroutine(SubirEnfermero(amb));
    }

    Vector3 Trasera(View amb, float y)
    {
        Transform t = amb.go.transform;
        Vector3 p = t.position - t.forward * (largoAmbulancia * 0.55f);
        p.y = y;
        return p;
    }

    IEnumerator BajarEnfermero(View amb)
    {
        Vector3 centro = ToWorld(amb.celda.x, amb.celda.y, sidewalkHeight);
        View paciente = views.Values
            .Where(x => x.kind == "ped" && (x.estado == "emergency" || x.estado == "being_assisted"))
            .OrderBy(x => (x.go.transform.position - centro).sqrMagnitude)
            .FirstOrDefault();
        var plantilla = enfermeroTemplate != null ? enfermeroTemplate
            : pedestrianTemplates != null && pedestrianTemplates.Length > 0 ? pedestrianTemplates[0] : null;
        if (paciente == null || plantilla == null) yield break;
        if ((paciente.go.transform.position - centro).sqrMagnitude > 9f) yield break;

        float y = paciente.go.transform.position.y;
        var go = Instantiate(plantilla, Trasera(amb, y), amb.go.transform.rotation, agentsParent);
        go.name = "Enfermero";
        go.SetActive(true);
        if (normalizarTamanos) Normalize(go, "ped");
        amb.enfermero = go;

        Vector3 lado = amb.go.transform.position - paciente.go.transform.position; lado.y = 0f;
        Vector3 destino = paciente.go.transform.position + (lado.sqrMagnitude > 1e-4f ? lado.normalized : Vector3.forward) * 0.2f;
        destino.y = y;
        while (go != null && amb.enfermero == go && (go.transform.position - destino).sqrMagnitude > 0.0004f)
        {
            Caminar(go.transform, destino, velocidadEnfermero);
            yield return null;
        }
        if (go != null && paciente.go != null)
        {
            Vector3 mira = paciente.go.transform.position - go.transform.position; mira.y = 0f;
            if (mira.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(mira);
        }
    }

    IEnumerator SubirEnfermero(View amb)
    {
        var go = amb.enfermero;
        amb.enfermero = null;
        for (float t = 0f; go != null && amb.go != null && t < 0.8f; t += Time.deltaTime)
        {
            Vector3 destino = Trasera(amb, go.transform.position.y);
            if ((go.transform.position - destino).sqrMagnitude < 0.01f) break;
            Caminar(go.transform, destino, velocidadEnfermero * 2.5f);
            yield return null;
        }
        if (go != null) yield return FadeOut(go);
    }

    static void Caminar(Transform t, Vector3 destino, float velocidad)
    {
        Vector3 dir = destino - t.position; dir.y = 0f;
        if (dir.sqrMagnitude > 1e-4f)
            t.rotation = Quaternion.Slerp(t.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);
        t.position = Vector3.MoveTowards(t.position, destino, velocidad * Time.deltaTime);
    }

    static void Mostrar(GameObject go, bool visible)
    {
        foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
    }

    IEnumerator FadeOut(GameObject go, float espera = 0f)
    {
        if (espera > 0f) yield return new WaitForSeconds(espera);
        if (go == null) yield break;
        Vector3 start = go.transform.localScale;
        for (float t = 0; t < fadeSeconds && go != null; t += Time.deltaTime)
        {
            go.transform.localScale = Vector3.Lerp(start, Vector3.zero, t / fadeSeconds);
            yield return null;
        }
        if (go == null) yield break;
        Destroy(go);
    }

    void Plan(View v, Vector3 target)
    {
        Transform tr = v.go.transform;
        v.from = tr.position;
        v.rotFrom = tr.rotation;
        Vector3 d = target - v.from;
        Vector3 flat = new Vector3(d.x, 0f, d.z);

        if (Mathf.Abs(flat.x) > 0.01f && Mathf.Abs(flat.z) > 0.01f)
        {
            Vector3 f = v.eje.sqrMagnitude > 1e-4f ? v.eje : tr.forward;
            bool alongX = Mathf.Abs(f.x) > Mathf.Abs(f.z);
            v.forward = alongX ? new Vector3(flat.x, d.y, 0f) : new Vector3(0f, d.y, flat.z);
            v.lateral = d - v.forward;
        }
        else
        {
            v.forward = d;
            v.lateral = Vector3.zero;
        }

        Vector3 heading = new Vector3(v.forward.x, 0f, v.forward.z);
        v.rotTo = heading.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(heading) : v.rotFrom;
    }

    void Interpolate(float t)
    {
        float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / Mathf.Max(0.05f, turnSmoothing)));
        float side = Mathf.SmoothStep(0f, 1f, t);
        foreach (var v in views.Values)
        {
            if (!v.go.activeSelf) continue;
            if (v.vehiculo) { MoverVehiculo(v, t); continue; }
            v.go.transform.position = v.from + v.forward * t + v.lateral * side;
            v.go.transform.rotation = Quaternion.Slerp(v.rotFrom, v.rotTo, turn);
        }
    }

    void MoverVehiculo(View v, float t)
    {
        Vector3 p1 = v.from + v.forward;
        float giro = 0f;
        float k = Mathf.Clamp01((v.paso + t) / Mathf.Max(1, v.pasos));

        if (v.quieto)
        {
            v.posIdeal = Vector3.Lerp(v.from, p1, Mathf.SmoothStep(0f, 1f, t));
            v.rotIdeal = Quaternion.Slerp(v.rotFrom, v.rotTo, Mathf.SmoothStep(0f, 1f, t));
        }
        else
        {
            float u = Avance(v, k);
            v.posIdeal = Hermite(v.from, v.m0, p1, v.m1, u, out var tangente);
            tangente.y = 0f;
            Vector3 rumbo = tangente.sqrMagnitude > 1e-5f ? tangente.normalized : v.rotTo * Vector3.forward;
            if (v.enCarril) rumbo = Limitar(rumbo, v.carril, anguloMaxCarril);
            v.rotIdeal = Quaternion.LookRotation(rumbo);

            Hermite(v.from, v.m0, p1, v.m1, Mathf.Min(1f, u + 0.25f), out var adelante);
            adelante.y = 0f;
            Vector3 luego = u >= 0.75f || adelante.sqrMagnitude < 1e-5f ? v.rotTo * Vector3.forward : adelante.normalized;
            giro = Vector3.SignedAngle(rumbo, luego, Vector3.up);
        }

        if (v.ruedas != null) v.ruedas.steer = Mathf.Clamp(giro * 1.5f, -anguloRuedas, anguloRuedas);
    }

    void LateUpdate()
    {
        float mezcla = suavizado > 0.001f ? 1f - Mathf.Exp(-Time.deltaTime / suavizado) : 1f;
        foreach (var v in views.Values)
        {
            if (!v.vehiculo || v.go == null || !v.go.activeSelf) continue;
            Transform tr = v.go.transform;
            if (suavizado > 0.001f)
                tr.position = Vector3.SmoothDamp(tr.position, v.posIdeal, ref v.velocidad, suavizado);
            else
                tr.position = v.posIdeal;
            tr.rotation = Quaternion.Slerp(tr.rotation, v.rotIdeal, mezcla);
        }
    }

    static float Avance(View v, float t)
    {
        if (v.entrada && v.salida) return Mathf.SmoothStep(0f, 1f, t);
        if (v.entrada) return t * t * (2f - t);
        if (v.salida) { float s = 1f - t; return 1f - s * s * (2f - s); }
        return t;
    }
}
