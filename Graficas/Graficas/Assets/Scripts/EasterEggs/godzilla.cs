using UnityEngine;

public class godzilla : MonoBehaviour
{
    public Light foco;
    public Renderer[] ojos;
    [ColorUsage(true, true)] public Color brilloOjos = new Color(3f, 0f, 6f);
    public float intensidadFoco = 20f;
    public float segundos = 8f;
    [Range(0f, 24f)] public float horaAparicion = 18f;

    CicloDia ciclo;
    MaterialPropertyBlock bloque;
    float nivel, alturaAsomado, alturaEscondido;

    void Awake()
    {
        if (foco != null) foco.enabled = false;
        alturaAsomado = transform.position.y;
        var rs = GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        alturaEscondido = alturaAsomado - b.size.y - 1f;
        if (foco != null)
        {
            foco.range = Mathf.Max(foco.range, Vector3.Distance(foco.transform.position, b.center) + b.extents.magnitude);
            foco.spotAngle = Mathf.Max(foco.spotAngle, 40f);
        }
    }

    void Start()
    {
        ciclo = FindAnyObjectByType<CicloDia>();
        bloque = new MaterialPropertyBlock();
        foreach (Transform hijo in transform) hijo.gameObject.SetActive(false);
    }

    void Update()
    {
        float h = ciclo != null ? ciclo.HoraVisual : -1f;
        bool noche = h >= 0f && (h >= horaAparicion || h < ciclo.horaAmanecer);
        nivel = Mathf.MoveTowards(nivel, noche ? 1f : 0f, Time.deltaTime / segundos);
        bool visible = nivel > 0f;
        foreach (Transform hijo in transform)
            if (hijo.gameObject.activeSelf != visible) hijo.gameObject.SetActive(visible);
        float subida = Mathf.SmoothStep(0f, 1f, nivel);

        var p = transform.position;
        transform.position = new Vector3(p.x, Mathf.Lerp(alturaEscondido, alturaAsomado, subida), p.z);

        float luz = Mathf.Clamp01((nivel - 0.7f) / 0.3f);
        if (foco != null)
        {
            foco.enabled = luz > 0f;
            foco.intensity = intensidadFoco * luz;
            if (luz > 0f && ojos.Length > 0) foco.transform.LookAt(Cabeza());
        }
        foreach (var r in ojos)
        {
            r.GetPropertyBlock(bloque);
            bloque.SetColor("_EmissionColor", brilloOjos * luz);
            r.SetPropertyBlock(bloque);
        }
    }

    Vector3 Cabeza()
    {
        Vector3 suma = Vector3.zero;
        foreach (var r in ojos) suma += r.bounds.center;
        return suma / ojos.Length;
    }
}
