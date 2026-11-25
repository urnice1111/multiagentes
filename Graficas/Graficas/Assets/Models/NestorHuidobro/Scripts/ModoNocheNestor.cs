using UnityEngine;
using UnityEngine.Rendering;

// Modo noche para la ciudad (Nestor).
// Activa este componente para que la ciudad se vea de noche; desactivalo para volver al dia.
// Guarda la iluminacion de dia la primera vez, asi se puede regresar sin perder nada.
[ExecuteAlways]
public class ModoNocheNestor : MonoBehaviour
{
    [Header("Noche")]
    public Color colorCielo = new Color(0.015f, 0.015f, 0.05f);
    public Color luzAmbiente = new Color(0.05f, 0.05f, 0.1f);
    [Range(0f, 1f)] public float intensidadLuna = 0.06f;
    public Color colorLuna = new Color(0.55f, 0.6f, 1f);
    public bool niebla = true;
    public Color colorNiebla = new Color(0.04f, 0.025f, 0.08f);
    [Range(0f, 0.05f)] public float densidadNiebla = 0.008f;

    // Valores de dia (se llenan solos)
    [SerializeField, HideInInspector] bool diaGuardado;
    [SerializeField, HideInInspector] Material cieloDia;
    [SerializeField, HideInInspector] AmbientMode ambienteModoDia;
    [SerializeField, HideInInspector] Color ambienteDia, nieblaColorDia, fondoCamaraDia;
    [SerializeField, HideInInspector] bool nieblaDia;
    [SerializeField, HideInInspector] FogMode nieblaModoDia;
    [SerializeField, HideInInspector] float nieblaDensidadDia, intensidadSolDia, reflejosDia;
    [SerializeField, HideInInspector] Color colorSolDia;
    [SerializeField, HideInInspector] CameraClearFlags fondoTipoDia;

    Light Sol()
    {
        if (RenderSettings.sun) return RenderSettings.sun;
        foreach (var l in FindObjectsByType<Light>())
            if (l.type == LightType.Directional) return l;
        return null;
    }

    void OnEnable() { Aplicar(); }
    void OnValidate() { if (isActiveAndEnabled) Aplicar(); }
    void OnDisable() { Restaurar(); }

    void Guardar()
    {
        var sol = Sol(); var cam = Camera.main;
        cieloDia = RenderSettings.skybox; ambienteModoDia = RenderSettings.ambientMode; ambienteDia = RenderSettings.ambientLight;
        nieblaDia = RenderSettings.fog; nieblaColorDia = RenderSettings.fogColor; nieblaModoDia = RenderSettings.fogMode; nieblaDensidadDia = RenderSettings.fogDensity;
        reflejosDia = RenderSettings.reflectionIntensity;
        if (sol) { intensidadSolDia = sol.intensity; colorSolDia = sol.color; }
        if (cam) { fondoTipoDia = cam.clearFlags; fondoCamaraDia = cam.backgroundColor; }
        diaGuardado = true;
    }

    public void Aplicar()
    {
        if (!diaGuardado) Guardar();
        var sol = Sol(); var cam = Camera.main;
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = luzAmbiente;
        RenderSettings.reflectionIntensity = 0.2f;
        RenderSettings.fog = niebla; RenderSettings.fogColor = colorNiebla;
        RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = densidadNiebla;
        if (sol) { sol.intensity = intensidadLuna; sol.color = colorLuna; }
        if (cam) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = colorCielo; }
    }

    public void Restaurar()
    {
        if (!diaGuardado) return;
        var sol = Sol(); var cam = Camera.main;
        RenderSettings.skybox = cieloDia; RenderSettings.ambientMode = ambienteModoDia; RenderSettings.ambientLight = ambienteDia;
        RenderSettings.reflectionIntensity = reflejosDia;
        RenderSettings.fog = nieblaDia; RenderSettings.fogColor = nieblaColorDia; RenderSettings.fogMode = nieblaModoDia; RenderSettings.fogDensity = nieblaDensidadDia;
        if (sol) { sol.intensity = intensidadSolDia; sol.color = colorSolDia; }
        if (cam) { cam.clearFlags = fondoTipoDia; cam.backgroundColor = fondoCamaraDia; }
    }
}
