using UnityEngine;

public class SemaforoMesa : MonoBehaviour
{
    public GameObject luzVerde;
    public GameObject luzRoja;

    public void SetGreen(bool green)
    {
        if (luzVerde) luzVerde.SetActive(green);
        if (luzRoja) luzRoja.SetActive(!green);
    }
}
