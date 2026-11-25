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
    public Key teclaVistaGeneral = Key.V;

    [Header("Cámara")]
    public Vector3 offsetAuto = new Vector3(0f, 0.9f, -1.6f);
    public Vector3 offsetPeaton = new Vector3(0f, 0.55f, -0.9f);
    public float suavizado = 5f;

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
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb[teclaAuto].wasPressedThisFrame) Siguiente("car");
            if (kb[teclaPeaton].wasPressedThisFrame) Siguiente("ped");
            if (kb[teclaAmbulancia].wasPressedThisFrame) Siguiente("amb");
            if (kb[teclaVistaGeneral].wasPressedThisFrame) { tipo = null; objetivo = null; }
        }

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
        Vector3 offset = tipo == "ped" ? offsetPeaton : offsetAuto;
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
            (tipo == "car" ? "Auto " : tipo == "ped" ? "Peatón " : "Ambulancia ") + objetivo.name;
        string paso = simulacion != null ? $"   Paso {simulacion.CurrentStep}" : "";
        GUI.Box(new Rect(10, 10, 430, 58),
            $"{sigue}{paso}\n{teclaAuto}: siguiente auto   {teclaPeaton}: peatón   {teclaAmbulancia}: ambulancia   {teclaVistaGeneral}: general", estilo);
    }
}
