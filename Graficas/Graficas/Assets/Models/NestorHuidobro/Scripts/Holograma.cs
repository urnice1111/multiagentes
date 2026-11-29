using UnityEngine;

// Anillo holografico que gira y flota sobre un edificio.
public class Holograma : MonoBehaviour
{
    public float giro = 40f;
    public float flotar = 0.08f;
    public float velocidadFlotar = 1.3f;
    Vector3 baseLocal; float desfase;

    void Start() { baseLocal = transform.localPosition; desfase = Random.value * 6f; }

    void Update()
    {
        transform.Rotate(0f, giro * Time.deltaTime, 0f, Space.World);
        transform.localPosition = baseLocal + Vector3.up * Mathf.Sin(Time.time * velocidadFlotar + desfase) * flotar;
    }
}
