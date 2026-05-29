using UnityEngine;

// Simple drift + bobbing motion for runtime-created lake fish so they read as alive
// even though they're not networked. Each client runs this locally on its own copy.
public sealed class LakeFishBobber : MonoBehaviour
{
    private Vector3 origin;
    private float phase;
    private float driftRadius;
    private float bobAmplitude;
    private float swimSpeed;

    private void Start()
    {
        origin = transform.position;
        phase = Random.value * Mathf.PI * 2f;
        driftRadius = Random.Range(0.4f, 1.2f);
        bobAmplitude = Random.Range(0.04f, 0.10f);
        swimSpeed = Random.Range(0.45f, 0.85f);
    }

    private void Update()
    {
        float t = Time.time * swimSpeed + phase;
        float dx = Mathf.Cos(t) * driftRadius;
        float dz = Mathf.Sin(t * 0.7f) * driftRadius * 0.8f;
        float dy = Mathf.Sin(t * 1.6f) * bobAmplitude;

        Vector3 next = origin + new Vector3(dx, dy, dz);
        Vector3 forward = next - transform.position;
        forward.y = 0f;
        if (forward.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, 90f, 0f), Time.deltaTime * 2.5f);
        transform.position = next;
    }
}
