using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

public class SimulationClient : MonoBehaviour
{
    [Header("Servidor")]
    public string serverUrl = "http://127.0.0.1:5001";
    public int stepsPerRequest = 10;

    [Header("Reproducción")]
    public float secondsPerStep = 0.5f;
    public float carHeight = 0f;
    public float sidewalkHeight = 0.1f;
    [Range(0.05f, 1f)] public float turnSmoothing = 0.35f;

    [Header("Modelos")]
    public GameObject[] carTemplates;
    public GameObject[] pedestrianTemplates;
    public GameObject ambulanceTemplate;
    public Transform agentsParent;
    public float fadeSeconds = 0.4f;
    public bool normalizarTamanos = true;
    public float alturaPeaton = 0.34f;
    public float largoAuto = 0.85f;
    public float largoAmbulancia = 0.95f;
    [Range(0f, 45f)] public float anguloCambioCarril = 20f;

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
    [Serializable] public class Frame { public int step; public AgentData[] cars; public AgentData[] pedestrians; public AgentData[] ambulances; public LightData[] lights; }
    [Serializable] public class StepsResponse { public bool running; public Frame[] frames; }

    class View
    {
        public GameObject go;
        public Vector3 from, forward, lateral;
        public Quaternion rotFrom, rotTo;
    }

    readonly Queue<Frame> pending = new Queue<Frame>();
    readonly Dictionary<string, View> views = new Dictionary<string, View>();
    readonly HashSet<string> finished = new HashSet<string>();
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

    void Start()
    {
        if (agentsParent == null) agentsParent = transform;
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

    IEnumerator Request()
    {
        requesting = true;
        using (var req = UnityWebRequest.Get($"{serverUrl}/steps?n={stepsPerRequest}"))
        {
            yield return req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"Servidor de simulación ({serverUrl}): {req.error}");
                yield return new WaitForSeconds(1f);
            }
            else
            {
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
        Sync("car", f.cars, carTemplates, carHeight);
        Sync("amb", f.ambulances, ambulanceTemplate ? new[] { ambulanceTemplate } : null, carHeight);
        Sync("ped", f.pedestrians, pedestrianTemplates, sidewalkHeight);

        if (f.lights != null)
            foreach (var l in f.lights)
                if (cellToLight.TryGetValue(new Vector2Int(l.x, l.y), out int g))
                    SetLight(g, l.green);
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
            bool done = (kind == "car" && a.arrived) || (kind == "ped" && (a.state == "arrived" || a.state == "attended"));
            float y = kind == "ped" && a.state == "crossing" ? carHeight : h;
            Vector3 target = ToWorld(a.x, a.y, y);
            if (!views.TryGetValue(key, out var v))
            {
                if (done) { finished.Add(key); continue; }
                var template = templates[Mathf.Abs(a.id) % templates.Length];
                if (template == null) continue;
                var go = Instantiate(template, target, Quaternion.identity, agentsParent);
                go.name = $"{template.name}_{a.id}";
                go.SetActive(true);
                if (normalizarTamanos) Normalize(go, kind);
                v = new View { go = go, from = target, rotFrom = go.transform.rotation, rotTo = go.transform.rotation };
                views[key] = v;
            }
            Plan(v, target);

            if (done)
            {
                finished.Add(key);
                views.Remove(key);
                v.go.transform.position = target;
                StartCoroutine(FadeOut(v.go));
            }
        }
    }

    void Normalize(GameObject go, string kind)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        float medida = kind == "ped" ? b.size.y : Mathf.Max(b.size.x, b.size.z);
        float objetivo = kind == "ped" ? alturaPeaton : kind == "amb" ? largoAmbulancia : largoAuto;
        if (medida > 1e-4f) go.transform.localScale *= objetivo / medida;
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

    IEnumerator FadeOut(GameObject go)
    {
        Vector3 start = go.transform.localScale;
        for (float t = 0; t < fadeSeconds && go != null; t += Time.deltaTime)
        {
            go.transform.localScale = Vector3.Lerp(start, Vector3.zero, t / fadeSeconds);
            yield return null;
        }
        if (go != null) Destroy(go);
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
            Vector3 f = tr.forward;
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
        float k = Mathf.Tan(anguloCambioCarril * Mathf.Deg2Rad) / 1.5f;
        foreach (var v in views.Values)
        {
            if (!v.go.activeSelf) continue;
            v.go.transform.position = v.from + v.forward * t + v.lateral * side;
            Quaternion rot = Quaternion.Slerp(v.rotFrom, v.rotTo, turn);
            if (v.lateral.sqrMagnitude > 1e-4f)
            {
                Vector3 tangent = v.forward + v.lateral * (6f * t * (1f - t) * k);
                tangent.y = 0f;
                if (tangent.sqrMagnitude > 1e-4f) rot = Quaternion.LookRotation(tangent);
            }
            v.go.transform.rotation = rot;
        }
    }
}