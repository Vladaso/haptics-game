using System.Collections;
using UnityEngine;

public class ResonanceSocket : MonoBehaviour
{
    [SerializeField] private float interactRadius = 3f;

    private Renderer[] renderers;
    private Coroutine activationRoutine;
    private bool activated;

    public bool Activated => activated;

    private void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
    }

    public bool CanInteract(Vector3 playerPosition)
    {
        return !activated && Vector3.Distance(playerPosition, transform.position) <= interactRadius;
    }

    public string InteractionHint(Vector3 playerPosition)
    {
        if (activated)
            return "Socket stabilized.";

        if (!CanInteract(playerPosition))
            return string.Empty;

        return ResonanceSurveyInventory.HasCoreRepairSet()
            ? "Press E to seat recovered materials and stabilize the socket."
            : "Socket requires stable stone, living root, and rich crystal.";
    }

    public bool TryActivate(Vector3 playerPosition)
    {
        if (!CanInteract(playerPosition) || !ResonanceSurveyInventory.HasCoreRepairSet())
            return false;

        activated = true;
        if (activationRoutine != null)
            StopCoroutine(activationRoutine);
        activationRoutine = StartCoroutine(ActivationPulse());
        return true;
    }

    private IEnumerator ActivationPulse()
    {
        float elapsed = 0f;
        while (elapsed < 2.8f)
        {
            elapsed += Time.deltaTime;
            float pulse = Mathf.Sin(Time.time * 13f) * 0.5f + 0.5f;
            Color color = Color.Lerp(new Color(0.18f, 0.95f, 1f), Color.white, pulse * 0.35f);
            float intensity = Mathf.Lerp(0.7f, 3.8f, pulse);

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null)
                    continue;

                MaterialPropertyBlock block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                block.SetColor("_BaseColor", color);
                block.SetColor("_EmissionColor", color * intensity);
                renderer.SetPropertyBlock(block);
            }

            yield return null;
        }
    }
}
