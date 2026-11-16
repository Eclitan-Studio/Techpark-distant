using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Plays a random synthesized guitar string when a VR hand or a brush
/// moves through the string trigger volume.
/// </summary>
public class GuitarStringPlayer : MonoBehaviour
{
    [SerializeField] private AudioSource audioSource;
    [Min(0.02f)] public float pluckCooldown = 0.12f;
    [Range(0f, 1f)] public float volume = 0.8f;

    private AudioClip[] clips;
    private float lastPluckTime = -10f;

    private static readonly string[] noteNames = { "E2", "A2", "D3", "G3", "B3", "E4" };
    private static readonly float[] noteFrequencies = { 82.41f, 110.00f, 146.83f, 196.00f, 246.94f, 329.63f };

    private void Awake()
    {
        if (audioSource == null)
            audioSource = GetComponentInParent<AudioSource>();

        if (audioSource == null)
            audioSource = gameObject.AddComponent<AudioSource>();

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 0.2f;
        audioSource.maxDistance = 10f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;

        clips = new AudioClip[noteFrequencies.Length];
        for (int i = 0; i < clips.Length; i++)
            clips[i] = BuildPluckClip(noteNames[i], noteFrequencies[i]);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsHandOrBrush(other))
            Pluck();
    }

    private void OnTriggerStay(Collider other)
    {
        if (IsHandOrBrush(other))
            Pluck();
    }

    private bool IsHandOrBrush(Collider other)
    {
        if (other == null) return false;
        if (other.CompareTag("LeftHand") || other.CompareTag("RightHand")) return true;
        if (other.GetComponentInParent<Brush>() != null) return true;
        // На случай, если у конкретной модели рук нет тегов LeftHand/RightHand:
        // любой коллайдер внутри XR-контроллера тоже считается рукой.
        if (other.GetComponentInParent<XRBaseInteractor>() != null) return true;
        return false;
    }

    private void Pluck()
    {
        if (clips == null || clips.Length == 0) return;
        if (Time.unscaledTime - lastPluckTime < pluckCooldown) return;
        lastPluckTime = Time.unscaledTime;

        int index = Random.Range(0, clips.Length);
        audioSource.pitch = Random.Range(0.94f, 1.06f);
        audioSource.PlayOneShot(clips[index], volume * Random.Range(0.75f, 1f));
    }

    private static AudioClip BuildPluckClip(string name, float frequency)
    {
        const int sampleRate = 44100;
        const float duration = 1.6f;
        int sampleCount = Mathf.RoundToInt(sampleRate * duration);
        float[] data = new float[sampleCount];

        float phase = 0f;
        for (int i = 0; i < sampleCount; i++)
        {
            float t = i / (float)sampleRate;

            // Быстрая атака + экспоненциальное затухание.
            float attack = 1f - Mathf.Exp(-t * 90f);
            float decay = Mathf.Exp(-t * 3.4f);
            float envelope = attack * decay;

            // Основной тон и гармоники, характерные для щипковой струны.
            float sample =
                Mathf.Sin(phase) * 0.58f +
                Mathf.Sin(phase * 2f + 0.03f) * 0.23f +
                Mathf.Sin(phase * 3f + 0.07f) * 0.12f +
                Mathf.Sin(phase * 4f + 0.11f) * 0.07f;

            phase += 2f * Mathf.PI * frequency / sampleRate;
            data[i] = Mathf.Clamp(sample * envelope * 0.35f, -0.9f, 0.9f);
        }

        AudioClip clip = AudioClip.Create("Guitar_" + name, sampleCount, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
