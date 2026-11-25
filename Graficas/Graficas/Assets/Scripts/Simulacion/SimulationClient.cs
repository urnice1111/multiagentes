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

    [Header("Semáforos")]
    public Transform[] semaforos;
    public Color verde = new Color(0.1f, 1f, 0.2f);
    public Color rojo = new Color(1f, 0.1f, 0.1f);
    public float intensidadEmision = 4f;
    public bool indicadoresVisibles = true;
    public float alturaIndicador = 0.35f;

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
    readonly List<Light>[] indicatorLights = new List<Light>[LightGroups.Length];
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
        for (int i = 0; i < lightRenderers.Length; i++)
        {
            var list = new List<Renderer>();
            if (semaforos[i] != null)
                foreach (var r in semaforos[i].GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("Light_Color")) list.Add(r);
            lightRenderers[i] = list.ToArray();
        }

        if (indicadoresVisibles) CreateIndicators();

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
            indicatorLights[g] = new List<Light>();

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

            // Esfera brillante arriba del poste
            if (semaforos != null && g < semaforos.Length && semaforos[g] != null)
            {
                float top = semaforos[g].position.y + 1f;
                var rs = semaforos[g].GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    Bounds b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    top = b.max.y;
                }
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(ball.GetComponent<Collider>());
                ball.name = $"Foco_{g + 1}";
                ball.transform.SetParent(root, false);
                ball.transform.position = new Vector3(semaforos[g].position.x, top + alturaIndicador, semaforos[g].position.z);
                ball.transform.localScale = Vector3.one * 0.35f;
                SetupIndicator(ball, unlit, g);

                var light = ball.AddComponent<Light>();
                light.type = LightType.Point;
                light.range = 2.5f;
                light.intensity = 3f;
                indicatorLights[g].Add(light);
            }
        }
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
        if (indicatorLights[g] != null)
            foreach (var l in indicatorLights[g]) l.color = c;

        var s = semaforos[g] ? semaforos[g].GetComponent<SemaforoMesa>() : null;
        if (s != null) { s.SetGreen(green); return; }

        if (g >= lightRenderers.Length) return;
        foreach (var r in lightRenderers[g])
        {
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            block.SetColor("_EmissionColor", c * intensidadEmision);
            r.SetPropertyBlock(block);
        }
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
        foreach (var v in views.Values)
        {
            if (!v.go.activeSelf) continue;
            v.go.transform.position = v.from + v.forward * t + v.lateral * side;
            v.go.transform.rotation = Quaternion.Slerp(v.rotFrom, v.rotTo, turn);
        }
    }
}