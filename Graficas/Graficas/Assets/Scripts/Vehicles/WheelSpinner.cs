using UnityEngine;

public class WheelSpinner : MonoBehaviour
{
    public Transform[] wheels;
    public float wheelRadius = 0f;
    [HideInInspector] public float steer;
    [HideInInspector] public Transform referencia;
    public float velocidadVolante = 90f;
    Vector3[] centersLocal;
    float radius;
    Vector3 lastPosition;
    float steerAplicado;
    bool[] delantera;

    void Start()
    {
        CacheWheels();
        lastPosition = transform.position;
    }

    public void CacheWheels()
    {
        if (wheels == null) wheels = new Transform[0];
        centersLocal = new Vector3[wheels.Length];
        float radiusSum = 0f;
        int count = 0;

        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null) continue;
            var renderers = wheels[i].GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) continue;

            Bounds b = renderers[0].bounds;
            for (int r = 1; r < renderers.Length; r++) b.Encapsulate(renderers[r].bounds);

            centersLocal[i] = transform.InverseTransformPoint(b.center);
            radiusSum += b.extents.y;
            count++;
        }
        radius = wheelRadius > 0f ? wheelRadius : (count > 0 ? radiusSum / count : 0.3f);
    }

    void LateUpdate()
    {
        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        if (delantera == null || delantera.Length != wheels.Length) BuscarDelanteras();

        float nuevo = Mathf.MoveTowards(steerAplicado, steer, velocidadVolante * Time.deltaTime);
        Girar(-steerAplicado);

        float distance = Vector3.Dot(delta, transform.forward);
        if (Mathf.Abs(distance) > 1e-6f && radius > 0f)
        {
            float degrees = distance / radius * Mathf.Rad2Deg;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] == null) continue;
                Vector3 center = transform.TransformPoint(centersLocal[i]);
                wheels[i].RotateAround(center, transform.right, degrees);
            }
        }

        steerAplicado = nuevo;
        Girar(steerAplicado);
    }

    void Girar(float grados)
    {
        if (Mathf.Abs(grados) < 1e-4f) return;
        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null || !delantera[i]) continue;
            wheels[i].RotateAround(transform.TransformPoint(centersLocal[i]), transform.up, grados);
        }
    }

    void BuscarDelanteras()
    {
        delantera = new bool[wheels.Length];
        Transform r = referencia != null ? referencia : transform;
        for (int i = 0; i < wheels.Length; i++)
            delantera[i] = wheels[i] != null &&
                Vector3.Dot(transform.TransformPoint(centersLocal[i]) - r.position, r.forward) > 0f;
    }
}