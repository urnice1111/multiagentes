using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public class PedestrianAnimator : MonoBehaviour
{
    [Header("Clips")]
    public AnimationClip idle;
    public AnimationClip walk;
    public AnimationClip enterCar;
    public AnimationClip exitCar;
    public AnimationClip lesionado;

    [Header("Ajustes")]
    public float walkThreshold = 0.05f;
    public float referenceWalkSpeed = 1f;
    public float blendSpeed = 3f;
    public float velocidadSubirBajar = 2.5f;

    const int IDLE = 0, WALK = 1, ENTER = 2, EXIT = 3, HERIDO = 4;

    Animator animator;
    PlayableGraph graph;
    AnimationMixerPlayable mixer;
    AnimationClip[] clips;
    AnimationClipPlayable[] playables;
    float[] weights;
    int oneShot = -1;
    float oneShotEnd;
    Vector3 lastPosition;
    float speed;
    bool herido;
    Transform cuerpo;
    Quaternion rotacionCuerpo;
    public bool IsBusy => oneShot >= 0;
    public float Speed => speed;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogError($"{name}: PedestrianAnimator necesita un Animator en el modelo.");
            enabled = false;
            return;
        }
        animator.applyRootMotion = false;

        clips = new[] { idle, walk, enterCar, exitCar, lesionado };
        playables = new AnimationClipPlayable[clips.Length];
        weights = new float[clips.Length];

        graph = PlayableGraph.Create(name + "_Peaton");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(graph, "Animacion", animator);
        mixer = AnimationMixerPlayable.Create(graph, clips.Length);
        output.SetSourcePlayable(mixer);

        for (int i = 0; i < clips.Length; i++)
        {
            if (clips[i] == null) continue;
            playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
            graph.Connect(playables[i], 0, mixer, i);
        }
        weights[IDLE] = 1f;
        mixer.SetInputWeight(IDLE, 1f);
        graph.Play();
        lastPosition = transform.position;
        cuerpo = animator.transform != transform ? animator.transform : null;
        if (cuerpo != null) rotacionCuerpo = cuerpo.localRotation;
    }

    public float DuracionSubir => enterCar != null ? enterCar.length / Mathf.Max(0.1f, velocidadSubirBajar) : 0f;
    public float DuracionBajar => exitCar != null ? exitCar.length / Mathf.Max(0.1f, velocidadSubirBajar) : 0f;

    public void SetHerido(bool valor)
    {
        if (valor && !herido && clips != null && clips[HERIDO] != null) playables[HERIDO].SetTime(0);
        herido = valor;
    }

    public void PlayExitCar() => PlayOnce(EXIT);
    public void PlayEnterCar() => PlayOnce(ENTER);

    void PlayOnce(int i)
    {
        if (clips == null || clips[i] == null) return;
        float velocidad = Mathf.Max(0.1f, velocidadSubirBajar);
        playables[i].SetTime(0);
        playables[i].SetSpeed(velocidad);
        oneShot = i;
        oneShotEnd = Time.time + clips[i].length / velocidad;
        for (int k = 0; k < weights.Length; k++) weights[k] = k == i ? 1f : 0f;
    }

    void Update()
    {
        Vector3 delta = transform.position - lastPosition;
        delta.y = 0f;
        float rawSpeed = Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;
        speed = Mathf.Lerp(speed, rawSpeed, 1f - Mathf.Exp(-12f * Time.deltaTime));
        lastPosition = transform.position;

        if (oneShot >= 0 && Time.time >= oneShotEnd) oneShot = -1;
        if (oneShot == EXIT && speed > walkThreshold) oneShot = -1;
        if (clips[HERIDO] != null)
        {
            float largo = clips[HERIDO].length;
            double t = playables[HERIDO].GetTime();
            if (largo > 0f && t >= largo) playables[HERIDO].SetTime(t % largo);
        }
        int target = oneShot >= 0 ? oneShot : herido && clips[HERIDO] != null ? HERIDO : (speed > walkThreshold ? WALK : IDLE);
        if (clips[target] == null) target = clips[IDLE] != null ? IDLE : target;

        float total = 0f;
        for (int i = 0; i < weights.Length; i++)
        {
            if (clips[i] == null) { weights[i] = 0f; continue; }
            weights[i] = Mathf.MoveTowards(weights[i], i == target ? 1f : 0f, blendSpeed * Time.deltaTime);
            total += weights[i];
        }
        for (int i = 0; i < weights.Length; i++)
            if (clips[i] != null) mixer.SetInputWeight(i, total > 0f ? weights[i] / total : 0f);

        if (cuerpo != null && clips[HERIDO] == null)
        {
            Quaternion meta = herido ? rotacionCuerpo * Quaternion.Euler(-85f, 0f, 0f) : rotacionCuerpo;
            cuerpo.localRotation = Quaternion.Slerp(cuerpo.localRotation, meta, 1f - Mathf.Exp(-6f * Time.deltaTime));
        }

        if (clips[WALK] != null && referenceWalkSpeed > 0f)
            playables[WALK].SetSpeed(Mathf.Clamp(speed / referenceWalkSpeed, 0.6f, 2f));
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}