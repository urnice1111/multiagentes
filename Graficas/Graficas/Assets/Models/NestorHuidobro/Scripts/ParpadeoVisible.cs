using UnityEngine;

// Prende y apaga el foquito de la baliza al mismo ritmo que su luz (LucesVivas en modo Parpadeo).
public class ParpadeoVisible : MonoBehaviour
{
    Renderer rend;
    LucesVivas luces;

    void Start()
    {
        rend = GetComponent<Renderer>();
        luces = GetComponentInParent<LucesVivas>();
    }

    void Update()
    {
        if (!rend) return;
        float vel = luces ? luces.velocidad : 0.8f;
        rend.enabled = Mathf.Repeat(Time.time * vel, 1f) < 0.55f;
    }
}
