using UnityEngine;

// Gira un reflector (con su haz de luz) barriendo la ciudad.
public class ReflectorGiratorio : MonoBehaviour
{
    [Tooltip("Grados por segundo")] public float velocidad = 25f;
    [Tooltip("Cuanto sube y baja el haz")] public float cabeceo = 12f;
    public float inclinacion = 55f;
    float desfase;

    void Start() { desfase = Random.value * 360f; }

    void Update()
    {
        float t = Time.time;
        float yaw = desfase + t * velocidad;
        float pitch = inclinacion + Mathf.Sin(t * 0.6f + desfase) * cabeceo;
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }
}
