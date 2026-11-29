using UnityEngine;

// Hace que las luces hijas vayan cambiando de color (rosa -> cian -> morado ...).
public class LucesColor : MonoBehaviour
{
    public float velocidad = 0.15f;
    public Color[] colores = { new Color(1f, 0.2f, 0.65f), new Color(0.15f, 0.85f, 1f), new Color(0.65f, 0.3f, 1f), new Color(1f, 0.55f, 0.2f) };
    Light[] luces; float desfase;

    void Start() { luces = GetComponentsInChildren<Light>(); desfase = Random.value * 10f; }

    void Update()
    {
        if (luces == null || colores.Length < 2) return;
        for (int i = 0; i < luces.Length; i++)
        {
            float t = Mathf.Repeat((Time.time + desfase) * velocidad + i * 0.25f, 1f) * colores.Length;
            int a = (int)t % colores.Length, b = (a + 1) % colores.Length;
            if (luces[i]) luces[i].color = Color.Lerp(colores[a], colores[b], t - (int)t);
        }
    }
}
