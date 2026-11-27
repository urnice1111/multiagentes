using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class CamaraSeguimiento : MonoBehaviour
{
    public SimulationClient simulacion;

    [Header("Teclas")]
    public Key teclaAuto = Key.C;
    public Key teclaPeaton = Key.P;
    public Key teclaAmbulancia = Key.A;
    public Key teclaMoto = Key.M;
    public Key teclaCombi = Key.B;
    public Key teclaVistaGeneral = Key.V;

    [Header("Cámara")]
    public Vector3 offsetAuto = new Vector3(0f, 0.9f, -1.6f);
    public Vector3 offsetMoto = new Vector3(0f, 0.6f, -1.1f);
    public Vector3 offsetPeaton = new Vector3(0f, 0.55f, -0.9f);
    public float suavizado = 5f;

    [Header("Vista general: mover la camara alrededor de la ciudad")]
    [Tooltip("Centro de la ciudad; si es (0,0,0) se calcula solo")]
    public Vector3 centroCiudad;
    public float velocidadGiro = 70f;      // grados por segundo con flechas izq/der
    public float velocidadInclinar = 40f;  // grados por segundo con flechas arriba/abajo
    public float velocidadZoom = 25f;      // metros por segundo con + / - (o la rueda)
    public float sensibilidadMouse = 0.25f;
    public float distanciaMin = 8f, distanciaMax = 120f;

    float giro, inclinacion, distancia;
    float giro0, inclinacion0, distancia0;

    string tipo;
    GameObject objetivo;
    readonly Dictionary<string, int> indice = new Dictionary<string, int>();
    Vector3 posGeneral;
    Quaternion rotGeneral;
    GUIStyle estilo;

    void Start()
    {
        posGeneral = transform.position;
        rotGeneral = transform.rotation;
        if (centroCiudad == Vector3.zero) centroCiudad = CalcularCentro();
        // convertir la vista inicial en giro / inclinacion / distancia alrededor del centro
        Vector3 d = transform.position - centroCiudad;
        distancia = Mathf.Clamp(d.magnitude, distanciaMin, distanciaMax);
        inclinacion = Mathf.Asin(Mathf.Clamp(d.y / Mathf.Max(0.01f, d.magnitude), -1f, 1f)) * Mathf.Rad2Deg;
        giro = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        giro0 = giro; inclinacion0 = inclinacion; distancia0 = distancia;
    }

    Vector3 CalcularCentro()
    {
        Bounds b = new Bounds(); bool hay = false;
        foreach (var r in FindObjectsByType<Renderer>())
        {
            if (r is ParticleSystemRenderer || r.bounds.size.magnitude > 120f || r.bounds.max.y > 80f || r.bounds.min.y < -3f) continue;
            if (!hay) { b = r.bounds; hay = true; } else b.Encapsulate(r.bounds);
        }
        return hay ? new Vector3(b.center.x, 0f, b.center.z) : Vector3.zero;
    }

    // Vistas rapidas: 1 sur, 2 este, 3 norte, 4 oeste, 5 desde arriba, 0 la vista inicial
    void VistaRapida(float g, float inc)
    {
        giro = g; inclinacion = inc;
    }

    void MoverVistaGeneral(Keyboard kb)
    {
        float dt = Time.unscaledDeltaTime;
        if (kb != null)
        {
            if (kb.leftArrowKey.isPressed || kb.qKey.isPressed) giro += velocidadGiro * dt;
            if (kb.rightArrowKey.isPressed || kb.eKey.isPressed) giro -= velocidadGiro * dt;
            if (kb.upArrowKey.isPressed) inclinacion += velocidadInclinar * dt;
            if (kb.downArrowKey.isPressed) inclinacion -= velocidadInclinar * dt;
            if (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed) distancia -= velocidadZoom * dt;
            if (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed) distancia += velocidadZoom * dt;
            if (kb.digit1Key.wasPressedThisFrame) VistaRapida(180f, 35f);
            if (kb.digit2Key.wasPressedThisFrame) VistaRapida(90f, 35f);
            if (kb.digit3Key.wasPressedThisFrame) VistaRapida(0f, 35f);
            if (kb.digit4Key.wasPressedThisFrame) VistaRapida(-90f, 35f);
            if (kb.digit5Key.wasPressedThisFrame) VistaRapida(giro, 85f);
            if (kb.digit6Key.wasPressedThisFrame) VistaRapida(giro, 12f);
        }
        var mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.rightButton.isPressed)
            {
                Vector2 m = mouse.delta.ReadValue();
                giro += m.x * sensibilidadMouse;
                inclinacion -= m.y * sensibilidadMouse;
            }
            float rueda = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(rueda) > 0.01f) distancia -= Mathf.Sign(rueda) * distancia * 0.08f;
        }
        inclinacion = Mathf.Clamp(inclinacion, 5f, 89f);
        distancia = Mathf.Clamp(distancia, distanciaMin, distanciaMax);
        Quaternion rot = Quaternion.Euler(inclinacion, giro + 180f, 0f);
        posGeneral = centroCiudad - rot * Vector3.forward * distancia;
        rotGeneral = rot;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb[teclaAuto].wasPressedThisFrame) Siguiente("car");
            if (kb[teclaPeaton].wasPressedThisFrame) Siguiente("ped");
            if (kb[teclaAmbulancia].wasPressedThisFrame) Siguiente("amb");
            if (kb[teclaMoto].wasPressedThisFrame) Siguiente("moto");
            if (kb[teclaCombi].wasPressedThisFrame) Siguiente("combi");
            if (kb[teclaVistaGeneral].wasPressedThisFrame) { tipo = null; objetivo = null; }
            if (kb.digit0Key.wasPressedThisFrame) { tipo = null; objetivo = null; giro = giro0; inclinacion = inclinacion0; distancia = distancia0; }
        }
        if (objetivo == null) MoverVistaGeneral(kb);

        if (tipo != null && (objetivo == null || !objetivo.activeInHierarchy))
            Siguiente(tipo);
    }

    void Siguiente(string t)
    {
        tipo = t;
        objetivo = null;
        if (simulacion == null) return;
        var lista = simulacion.ActiveAgents(t);
        if (lista.Count == 0) return;
        indice.TryGetValue(t, out int i);
        i = (i + 1) % lista.Count;
        indice[t] = i;
        objetivo = lista[i];
    }

    void LateUpdate()
    {
        float k = 1f - Mathf.Exp(-suavizado * Time.deltaTime);
        if (objetivo == null)
        {
            transform.position = Vector3.Lerp(transform.position, posGeneral, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, rotGeneral, k);
            return;
        }

        Transform tr = objetivo.transform;
        Vector3 offset = tipo == "ped" ? offsetPeaton : tipo == "moto" ? offsetMoto : offsetAuto;
        Vector3 deseada = tr.position + tr.rotation * offset;
        Vector3 mira = tr.position + Vector3.up * offset.y * 0.4f;
        transform.position = Vector3.Lerp(transform.position, deseada, k);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(mira - transform.position), k);
    }

    void OnGUI()
    {
        if (estilo == null)
        {
            estilo = new GUIStyle(GUI.skin.box) { fontSize = 16, alignment = TextAnchor.UpperLeft };
            estilo.normal.textColor = Color.white;
        }
        string sigue = objetivo == null ? "Vista general" :
            (tipo == "car" ? "Auto " : tipo == "ped" ? "Peatón " : tipo == "moto" ? "Moto " : tipo == "combi" ? "Combi " : "Ambulancia ") + objetivo.name;
        string paso = simulacion != null ? $"   Paso {simulacion.CurrentStep}" : "";
<<<<<<< Updated upstream
        GUI.Box(new Rect(10, 10, 560, 100),
            $"{sigue}{paso}\n{teclaAuto}: siguiente auto   {teclaPeaton}: peatón   {teclaAmbulancia}: ambulancia   {teclaVistaGeneral}: general" +
            "\nFlechas / Q E / clic derecho: girar   + - / rueda: acercar" +
            "\n1 sur  2 este  3 norte  4 oeste  5 arriba  6 a ras de calle  0 inicial", estilo);
=======
        GUI.Box(new Rect(10, 10, 600, 58),
            $"{sigue}{paso}\n{teclaAuto}: siguiente auto   {teclaPeaton}: peatón   {teclaAmbulancia}: ambulancia   {teclaMoto}: moto   {teclaCombi}: combi   {teclaVistaGeneral}: general", estilo);
>>>>>>> Stashed changes
    }
}
