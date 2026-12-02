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


    [Header("Reproducción")]
    public float secondsPerStep = 0.5f;
    public float tiempoCaminarAmbulancia = 1.2f;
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
    [Range(0f, 45f)] public float anguloCambioCarril = 20f;
    [Range(0f, 45f)] public float anguloAnticipacionGiro = 22f;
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

    [Serializable] public class AgentData { public int id; public int x; public int y; public bool arrived; public string state; }
    [Serializable] public class LightData { public int x; public int y; public bool green; }
    [Serializable] public class Frame { public int step; public AgentData[] cars; public AgentData[] pedestrians; public AgentData[] ambulances; public AgentData[] motorcycles; public AgentData[] combis; public LightData[] lights; public string mode; public int hour = -1; public int minute = -1; public int target_cars = -1; }
    [Serializable] public class StepsResponse { public bool running; public Frame[] frames; }

    enum Curva { Rapida, Entrada, Salida, Lineal }

    class View
    {
        public GameObject go;
        public Vector3 from, forward, lateral, eje;
        public Quaternion rotFrom, rotTo;
        public Curva curva;
        public WheelSpinner ruedas;
        public PedestrianAnimator peaton;
        public string estado;
        public float retenidoHasta;
    }

    readonly Queue<Frame> pending = new Queue<Frame>();
    readonly Dictionary<string, View> views = new Dictionary<string, View>();
    readonly HashSet<string> finished = new HashSet<string>();
    readonly Dictionary<string, Vector2Int> siguiente = new Dictionary<string, Vector2Int>();
    readonly Dictionary<string, List<Vector2Int>> futuro = new Dictionary<string, List<Vector2Int>>();
    public int pasosAnticipacion = 12;
    readonly HashSet<Vector2Int> celdasVehiculos = new HashSet<Vector2Int>();
    public float separacionMoto = 0.28f;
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
        modoNoche = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include)
            .FirstOrDefault(m => m.GetType().Name == "ModoNocheNestor");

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
        while (running || pending.Count > 0)
        {
            if (pending.Count < stepsPerRequest && running && !requesting)
                StartCoroutine(Request());

            if (pending.Count == 0) { yield return null; continue; }

            Apply(pending.Dequeue());
            for (float t = 0; t < secondsPerStep; t += Time.deltaTime)
            {
                Interpolate(t / secondsPerStep);
                yield return null;
            }
            Interpolate(1f);
        }
        Debug.Log($"Simulación terminada en el paso {CurrentStep}.");
    }

    bool conectado, avisoEspera;

    IEnumerator Request()
    {
        requesting = true;
        using (var req = UnityWebRequest.Get($"{urlServidor}/steps?n={stepsPerRequest}&mode={(modo == ModoSimulacion.Dia ? "day" : "sandbox")}&start_hour={horaInicio}"))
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
                yield return new WaitForSeconds(1f);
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
        siguiente.Clear();
        futuro.Clear();
        int i = 0;
        foreach (var n in pending)
        {
            if (i++ >= pasosAnticipacion) break;
            bool primero = i == 1;
            Guardar("car", n.cars, primero); Guardar("amb", n.ambulances, primero); Guardar("moto", n.motorcycles, primero); Guardar("combi", n.combis, primero);
        }
        celdasVehiculos.Clear();
        foreach (var arr in new[] { f.cars, f.ambulances, f.combis })
            if (arr != null) foreach (var a in arr) celdasVehiculos.Add(new Vector2Int(a.x, a.y));

        Sync("car", f.cars, carTemplates, carHeight);
        Sync("amb", f.ambulances, ambulanceTemplate ? new[] { ambulanceTemplate } : null, carHeight);
        Sync("moto", f.motorcycles, motoTemplate ? new[] { motoTemplate } : null, carHeight);
        Sync("combi", f.combis, combiTemplate ? new[] { combiTemplate } : null, carHeight);
        Sync("ped", f.pedestrians, pedestrianTemplates, sidewalkHeight);

        if (f.lights != null)
            foreach (var l in f.lights)
                if (cellToLight.TryGetValue(new Vector2Int(l.x, l.y), out int g))
                    SetLight(g, l.green);
    }

    void Guardar(string kind, AgentData[] agents, bool primero)
    {
        if (agents == null) return;
        foreach (var a in agents)
        {
            string key = kind + a.id;
            var celda = new Vector2Int(a.x, a.y);
            if (primero) siguiente[key] = celda;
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
        foreach (var a in agents)
        {
            string key = kind + a.id;
            if (finished.Contains(key)) continue;
            bool done = ((kind == "car" || kind == "moto") && a.arrived) || (kind == "ped" && (a.state == "arrived" || a.state == "attended"));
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
                if (kind != "ped") PrepararVehiculo(go, kind);
                v = new View { go = go, from = target, rotFrom = go.transform.rotation, rotTo = go.transform.rotation };
                v.ruedas = go.GetComponentInChildren<WheelSpinner>();
                if (v.ruedas != null) v.ruedas.referencia = go.transform;
                views[key] = v;
            }
            if (kind == "moto" && celdasVehiculos.Contains(new Vector2Int(a.x, a.y)))
            {
                Vector3 f = Eje(v);
                if (f.sqrMagnitude > 1e-4f) target += Vector3.Cross(Vector3.up, f) * separacionMoto;
            }
            var celda = new Vector2Int(a.x, a.y);
            futuro.TryGetValue(key, out var fut);
            bool cambioCarril = false;
            if (kind != "ped" && fut != null)
            {
                Vector3 d = target - v.go.transform.position; d.y = 0f;
                Vector3 dSig = ProximoMovimiento(celda, fut, 0);
                Vector3 fw = Eje(v);
                bool perpendicular = d.sqrMagnitude > 0.25f && fw.sqrMagnitude > 1e-4f &&
                    Mathf.Abs(Vector3.Dot(d.normalized, fw)) < 0.3f;
                bool sigueDeLado = Vector3.Dot(dSig, d.normalized) > 0.7f;
                cambioCarril = perpendicular && !sigueDeLado;
            }
            Plan(v, target, cambioCarril);
            if (kind != "ped")
            {
                Orientar(v, celda, fut, cambioCarril);
                Girar(v, key, a, target);
            }
            else EstadoPeaton(v, a.state);

            if (done)
            {
                finished.Add(key);
                views.Remove(key);
                if (kind == "ped" && a.state == "attended" && v.peaton != null)
                    StartCoroutine(Recoger(v.go, v.peaton));
                else
                {
                    v.go.transform.position = target;
                    StartCoroutine(FadeOut(v.go));
                }
            }
        }
    }

    void Orientar(View v, Vector2Int celda, List<Vector2Int> fut, bool cambioCarril)
    {
        Vector3 avance = new Vector3(v.forward.x, 0f, v.forward.z);
        if (cambioCarril || avance.sqrMagnitude < 0.25f) return;
        Vector3 din = Snap4(avance);
        v.eje = din;
        v.rotTo = Quaternion.LookRotation(Rumbo8(din, celda, fut));
        bool diagFrom = EsDiagonal(v.rotFrom * Vector3.forward), diagTo = EsDiagonal(v.rotTo * Vector3.forward);
        v.curva = diagFrom && diagTo ? Curva.Lineal : diagTo ? Curva.Entrada : diagFrom ? Curva.Salida : Curva.Rapida;
    }

    // Rumbo al llegar a `celda`: diagonal si en el siguiente paso dobla y sigue en esa dirección (curva), recto si no.
    static Vector3 Rumbo8(Vector3 din, Vector2Int celda, List<Vector2Int> fut)
    {
        if (fut == null || fut.Count == 0 || fut[0] == celda) return din;
        Vector3 dout = Direccion(celda, fut[0]);
        if (Mathf.Abs(Vector3.Dot(din, dout)) > 0.3f) return din;
        Vector3 despues = ProximoMovimiento(fut[0], fut, 1);
        if (Vector3.Dot(despues, dout) < 0.7f) return din;
        return (din + dout).normalized;
    }

    static Vector3 ProximoMovimiento(Vector2Int desde, List<Vector2Int> fut, int inicio)
    {
        if (fut == null) return Vector3.zero;
        for (int i = inicio; i < fut.Count; i++)
            if (fut[i] != desde) return Direccion(desde, fut[i]);
        return Vector3.zero;
    }

    static Vector3 Direccion(Vector2Int a, Vector2Int b) => new Vector3(b.x - a.x, 0f, b.y - a.y).normalized;

    static Vector3 Snap4(Vector3 f) =>
        Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector3(Mathf.Sign(f.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(f.z));

    static bool EsDiagonal(Vector3 f)
    {
        f.y = 0f;
        if (f.sqrMagnitude < 1e-4f) return false;
        f.Normalize();
        return Mathf.Abs(f.x) > 0.5f && Mathf.Abs(f.z) > 0.5f;
    }

    static Vector3 Eje(View v)
    {
        if (v.eje.sqrMagnitude > 1e-4f) return v.eje;
        Vector3 f = v.go.transform.forward; f.y = 0f;
        return f.sqrMagnitude > 1e-4f ? Snap4(f) : Vector3.zero;
    }

    void Girar(View v, string key, AgentData a, Vector3 target)
    {
        float giro = 0f;
        Vector3 rumbo = v.rotTo * Vector3.forward; rumbo.y = 0f;
        if (siguiente.TryGetValue(key, out var sig) && rumbo.sqrMagnitude > 1e-4f)
        {
            Vector3 dSig = ToWorld(sig.x, sig.y, 0f) - ToWorld(a.x, a.y, 0f); dSig.y = 0f;
            bool diagonal = Mathf.Abs(dSig.x) > 0.1f && Mathf.Abs(dSig.z) > 0.1f;
            if (dSig.sqrMagnitude > 0.25f && !diagonal)
            {
                rumbo.Normalize(); dSig.Normalize();
                float dot = Vector3.Dot(rumbo, dSig);
                if (dot < -0.7f) giro = -1f;
                else if (dot < 0.3f) giro = Mathf.Sign(Vector3.Cross(rumbo, dSig).y);
            }
        }

        Vector3 movimiento = target - v.from; movimiento.y = 0f;
        bool quieto = movimiento.sqrMagnitude < 0.01f;
        if (quieto && giro != 0f)
        {
            Vector3 f = v.rotFrom * Vector3.forward; f.y = 0f;
            Vector3 eje = Mathf.Abs(f.x) > Mathf.Abs(f.z) ? new Vector3(Mathf.Sign(f.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(f.z));
            v.rotTo = Quaternion.LookRotation(eje) * Quaternion.Euler(0f, giro * anguloAnticipacionGiro, 0f);
        }

        if (v.ruedas == null) return;
        float vuelta = Vector3.SignedAngle(v.rotFrom * Vector3.forward, v.rotTo * Vector3.forward, Vector3.up);
        if (Mathf.Abs(vuelta) > 30f && !quieto) v.ruedas.steer = Mathf.Sign(vuelta) * anguloRuedas;
        else v.ruedas.steer = giro * anguloRuedas;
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

    void PrepararVehiculo(GameObject go, string kind)
    {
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

        if (!lucesDeNoche) return;
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var x in rs) b.Encapsulate(x.bounds);
        Transform tr = go.transform;
        Vector3 min = tr.InverseTransformPoint(b.min), max = tr.InverseTransformPoint(b.max);
        Vector3 lo = Vector3.Min(min, max), hi = Vector3.Max(min, max), size = hi - lo;

        var grupo = new GameObject("Luces_Vehiculo").transform;
        grupo.SetParent(tr, false);
        float alto = lo.y + size.y * (kind == "moto" ? 0.55f : 0.42f);
        float[] lados = kind == "moto" ? new[] { 0f } : new[] { -0.3f, 0.3f };
        Vector2 tam = new Vector2(size.x * (kind == "moto" ? 0.25f : 0.16f), size.y * 0.09f);
        foreach (float lado in lados)
        {
            Foco(grupo, new Vector3(lo.x + size.x * (0.5f + lado), alto, hi.z + size.z * 0.005f), Quaternion.Euler(0f, 180f, 0f), tam, colorFaros * intensidadFaros);
            Foco(grupo, new Vector3(lo.x + size.x * (0.5f + lado), alto, lo.z - size.z * 0.005f), Quaternion.identity, tam, colorCalaveras * intensidadCalaveras);
        }
        grupo.gameObject.SetActive(EsDeNoche());
        lucesVehiculos.Add(grupo.gameObject);
    }

    void Foco(Transform padre, Vector3 pos, Quaternion rot, Vector2 tam, Color color)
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
    }

    readonly Dictionary<Color, Material> materialesFoco = new Dictionary<Color, Material>();
    readonly List<GameObject> lucesVehiculos = new List<GameObject>();
    MonoBehaviour modoNoche;
    bool ultimoNoche;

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

    bool EsDeNoche() => modoNoche != null && modoNoche.enabled && modoNoche.gameObject.activeInHierarchy;

    void Update()
    {
        bool noche = EsDeNoche();
        if (noche == ultimoNoche) return;
        ultimoNoche = noche;
        lucesVehiculos.RemoveAll(g => g == null);
        foreach (var g in lucesVehiculos) g.SetActive(noche);
    }

    void OnGUI()
    {
        if (!mostrarReloj || Hora < 0) return;
        var estilo = new GUIStyle(GUI.skin.box) { fontSize = 22, alignment = TextAnchor.MiddleCenter, richText = true };
        string texto = $"{Hora:00}:{Minuto:00}";
        if (AutosObjetivo >= 0) texto += $"\n<size=13>autos: {AutosObjetivo}</size>";
        GUI.Box(new Rect(Screen.width - 130, 10, 120, 60), texto, estilo);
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

    IEnumerator Recoger(GameObject go, PedestrianAnimator anim)
    {
        Vector3 aqui = go.transform.position;
        View amb = views.Where(kv => kv.Key.StartsWith("amb")).Select(kv => kv.Value)
            .OrderBy(x => (x.go.transform.position - aqui).sqrMagnitude).FirstOrDefault();
        float subir = Mathf.Max(0.3f, anim.DuracionSubir);
        if (amb != null) amb.retenidoHasta = Time.time + 0.5f + tiempoCaminarAmbulancia + subir + 0.2f;

        anim.SetHerido(false);
        yield return new WaitForSeconds(0.5f);

        if (amb != null && go != null)
        {
            Transform t = amb.go.transform;
            Vector3 destino = t.position - t.forward * 0.4f;
            destino.y = go.transform.position.y;
            float velocidad = Mathf.Max(0.5f, Vector3.Distance(go.transform.position, destino) / tiempoCaminarAmbulancia);
            while (go != null && (go.transform.position - destino).sqrMagnitude > 0.0004f)
            {
                Vector3 dir = destino - go.transform.position; dir.y = 0f;
                if (dir.sqrMagnitude > 1e-4f)
                    go.transform.rotation = Quaternion.Slerp(go.transform.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);
                go.transform.position = Vector3.MoveTowards(go.transform.position, destino, velocidad * Time.deltaTime);
                yield return null;
            }
            if (go == null) yield break;
            Vector3 mira = t.position - go.transform.position; mira.y = 0f;
            if (mira.sqrMagnitude > 1e-4f) go.transform.rotation = Quaternion.LookRotation(mira);
        }

        anim.PlayEnterCar();
        yield return new WaitForSeconds(subir);
        if (go != null) Destroy(go);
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
        lucesVehiculos.RemoveAll(g => g == null || g.transform.IsChildOf(go.transform));
        Destroy(go);
    }

    void Plan(View v, Vector3 target, bool cambioCarril = false)
    {
        Transform tr = v.go.transform;
        v.from = tr.position;
        v.rotFrom = tr.rotation;
        v.curva = Curva.Rapida;
        Vector3 d = target - v.from;
        Vector3 flat = new Vector3(d.x, 0f, d.z);

        if (cambioCarril)
        {
            v.forward = Vector3.zero;
            v.lateral = d;
            v.rotTo = v.rotFrom;
            return;
        }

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
        float entrada = t * t, salida = 1f - (1f - t) * (1f - t);
        float k = Mathf.Tan(anguloCambioCarril * Mathf.Deg2Rad) / 1.5f;
        foreach (var v in views.Values)
        {
            if (!v.go.activeSelf || Time.time < v.retenidoHasta) continue;
            v.go.transform.position = v.from + v.forward * t + v.lateral * side;
            float giro = v.curva == Curva.Entrada ? entrada : v.curva == Curva.Salida ? salida : v.curva == Curva.Lineal ? t : turn;
            Quaternion rot = Quaternion.Slerp(v.rotFrom, v.rotTo, giro);
            if (v.lateral.sqrMagnitude > 1e-4f)
            {
                Vector3 avance = v.forward.sqrMagnitude > 1e-4f ? v.forward : v.rotFrom * Vector3.forward * 1.5f;
                Vector3 tangent = avance + v.lateral * (6f * t * (1f - t) * k);
                tangent.y = 0f;
                if (tangent.sqrMagnitude > 1e-4f) rot = Quaternion.LookRotation(tangent);
            }
            v.go.transform.rotation = rot;
        }
    }
}