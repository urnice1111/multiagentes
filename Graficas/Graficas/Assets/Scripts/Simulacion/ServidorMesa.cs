using System.Diagnostics;
using System.IO;
using UnityEngine;

[DefaultExecutionOrder(-100)]
public class ServidorMesa : MonoBehaviour
{
    public bool lanzarAlDarPlay = true;
    public string carpetaSimulacion = "../../../SistemaMultiagente";
    public int puerto = 5002;

    Process proceso;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Instalar()
    {
        var cliente = FindFirstObjectByType<SimulationClient>();
        if (cliente != null && cliente.GetComponent<ServidorMesa>() == null)
            cliente.gameObject.AddComponent<ServidorMesa>();
    }

    void Awake()
    {
        if (!lanzarAlDarPlay) return;
        string carpeta = Path.GetFullPath(Path.Combine(Application.dataPath, carpetaSimulacion));
        string python = Path.Combine(carpeta, "venv", "Scripts", "python.exe");
        if (!File.Exists(python)) python = Path.Combine(carpeta, "venv", "bin", "python");
        if (!File.Exists(python))
        {
            UnityEngine.Debug.LogWarning($"No encontré el Python del venv en {carpeta}; usa un servidor ya abierto.");
            return;
        }

        proceso = Process.Start(new ProcessStartInfo
        {
            FileName = python,
            Arguments = $"-m flask --app server run --port {puerto}",
            WorkingDirectory = carpeta,
            UseShellExecute = false,
            CreateNoWindow = true,
        });

        var cliente = GetComponent<SimulationClient>();
        if (cliente != null) cliente.serverUrl = $"http://127.0.0.1:{puerto}";
        UnityEngine.Debug.Log($"Servidor de Mesa iniciado en el puerto {puerto}.");
    }

    void OnDestroy()
    {
        if (proceso != null && !proceso.HasExited) proceso.Kill();
        proceso = null;
    }
}
