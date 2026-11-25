using UnityEngine;

// Mueve la textura del agua (como reflejos que corren) y la hace brillar suavemente.
public class AguaAnimada : MonoBehaviour
{
    public Vector2 velocidad = new Vector2(0.06f, 0.035f);
    public float ondulacion = 0.03f;
    [Range(0f, 1f)] public float pulso = 0.25f;

    Material mat;
    Color colorBase;
    Vector2 escala;

    void Start()
    {
        var r = GetComponent<Renderer>();
        if (!r) return;
        mat = r.material; // copia propia en ejecucion
        colorBase = mat.GetColor("_BaseColor");
    }

    void Update()
    {
        if (!mat) return;
        float t = Time.time;
        var mover = velocidad * t + new Vector2(Mathf.Sin(t * 1.3f), Mathf.Cos(t * 1.1f)) * ondulacion;
        mat.SetTextureOffset("_BaseMap", mover);
        mat.SetColor("_BaseColor", colorBase * (1f + pulso * Mathf.Sin(t * 2.1f)));
    }
}
