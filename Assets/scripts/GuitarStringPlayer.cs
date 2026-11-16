using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

/// <summary>
/// Plays a short recorded open-string pluck when a VR hand or the brush
/// actually sweeps through the guitar string trigger volume.
/// Only OnTriggerEnter is used: there is no continuous drone while the hand
/// merely rests near the strings.
/// </summary>
public class GuitarStringPlayer : MonoBehaviour
{
    [Header("Recorded string samples")]
    [Tooltip("Ordered from high E to low E: E4, B3, G3, D3, A2, E2.")]
    [SerializeField] private AudioClip[] openStringClips = new AudioClip[6];

    [SerializeField] private AudioSource audioSource;

    [Header("Pluck response")]
    [Range(0f, 1f)] public float volume = 0.7f;
    [Min(0.02f)] public float pluckCooldown = 0.25f;

    [Tooltip("Minimum hand/brush speed (m/s) required to register a pluck.")]
    [Min(0f)] public float minHandSpeed = 0.12f;

    [Header("String layout")]
    [Tooltip("Local X position of each string. Same order as openStringClips (E4 -> E2, descending local X).")]
    [SerializeField] private float[] stringLocalX = { 0.069f, 0.056f, 0.043f, 0.027f, 0.010f, -0.005f };

    private float lastPluckTime = -10f;

    private readonly Dictionary<Collider, Vector3> lastHandPositions = new Dictionary<Collider, Vector3>();
    private readonly List<Collider> trackedHandColliders = new List<Collider>();

    private void Awake()
    {
        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        ConfigureAudioSource();
        CacheHandColliders();
    }

    private void ConfigureAudioSource()
    {
        if (audioSource == null) return;

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 0.3f;
        audioSource.maxDistance = 10f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.dopplerLevel = 0.2f;
        audioSource.volume = volume;
    }

    private void CacheHandColliders()
    {
        trackedHandColliders.Clear();
        lastHandPositions.Clear();

        foreach (var interactor in FindObjectsOfType<XRBaseInteractor>(true))
            AddTrackedColliders(interactor);

        foreach (var brush in FindObjectsOfType<Brush>(true))
            AddTrackedColliders(brush);

        foreach (var collider in FindObjectsOfType<Collider>(true))
        {
            if (IsHandOrBrush(collider))
                AddTracked(collider);
        }
    }

    private void AddTrackedColliders(Component root)
    {
        if (root == null) return;
        foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            AddTracked(collider);
    }

    private void AddTracked(Collider collider)
    {
        if (collider == null || trackedHandColliders.Contains(collider)) return;
        trackedHandColliders.Add(collider);
        lastHandPositions[collider] = collider.bounds.center;
    }

    private void Update()
    {
        // Remember where every known hand/brush collider was during the last
        // rendered frame, so a trigger enter can estimate its sweep speed.
        for (int i = 0; i < trackedHandColliders.Count; i++)
        {
            var collider = trackedHandColliders[i];
            if (collider == null) continue;
            lastHandPositions[collider] = collider.bounds.center;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsHandOrBrush(other)) return;

        Vector3 currentPosition = other.bounds.center;
        float speed = EstimateSpeed(other, currentPosition);
        lastHandPositions[other] = currentPosition;

        if (speed < minHandSpeed) return;

        Pluck(currentPosition);
    }

    /// <summary>
    /// Only OnTriggerEnter is handled on purpose. A huge OnTriggerStay would
    /// pluck continuously whenever the hand is anywhere near the guitar.
    /// </summary>
    private float EstimateSpeed(Collider other, Vector3 currentPosition)
    {
        if (other.attachedRigidbody != null && !other.attachedRigidbody.isKinematic)
            return other.attachedRigidbody.velocity.magnitude;

        Vector3 previousPosition;
        if (lastHandPositions.TryGetValue(other, out previousPosition))
        {
            float deltaTime = Mathf.Max(Time.deltaTime, 1f / 120f);
            return (currentPosition - previousPosition).magnitude / deltaTime;
        }

        // First contact for a collider that was not cached yet: allow it.
        return minHandSpeed;
    }

    private bool IsHandOrBrush(Collider other)
    {
        if (other == null) return false;
        if (other.CompareTag("LeftHand") || other.CompareTag("RightHand")) return true;
        if (other.GetComponentInParent<Brush>() != null) return true;
        // Fallback for hand models without the hand tags.
        if (other.GetComponentInParent<XRBaseInteractor>() != null) return true;
        return false;
    }

    private void Pluck(Vector3 worldPoint)
    {
        if (openStringClips == null || openStringClips.Length == 0) return;
        if (audioSource == null) return;
        if (Time.unscaledTime - lastPluckTime < pluckCooldown) return;

        float localX = transform.InverseTransformPoint(worldPoint).x;
        int index = NearestStringIndex(localX);
        if (index < 0 || index >= openStringClips.Length) return;

        AudioClip clip = openStringClips[index];
        if (clip == null) return;

        lastPluckTime = Time.unscaledTime;
        audioSource.Stop();
        audioSource.pitch = Random.Range(0.97f, 1.03f);
        audioSource.PlayOneShot(clip, volume * Random.Range(0.85f, 1f));
    }

    private int NearestStringIndex(float localX)
    {
        if (stringLocalX == null || stringLocalX.Length == 0) return 0;

        int nearest = 0;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < stringLocalX.Length; i++)
        {
            float distance = Mathf.Abs(localX - stringLocalX[i]);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = i;
            }
        }
        return nearest;
    }
}
