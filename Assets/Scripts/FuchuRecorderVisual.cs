using UnityEngine;

/// <summary>Appearance only; never changes the actor's collider, movement or ownership.</summary>
public sealed class FuchuRecorderVisual : MonoBehaviour
{
    public AnimationClip[] clips;
    private Animation animationPlayer;
    private string current;
    private bool jumping;
    private Transform hips;
    private Vector3 hipsRest;
    private int animatedFrame;
    internal static string ModelName(string colorName)
    {
        switch (colorName)
        {
            case "赤": return "Riku";
            case "青": return "Ren";
            case "黄": return "Toru";
            case "緑": return "Akari";
            case "紫": return "Mio";
            default: return null;
        }
    }

    internal static FuchuRecorderVisual Attach(Transform actor, MeshRenderer fallback, string colorName)
    {
        string model = ModelName(colorName);
        foreach (var existing in actor.GetComponentsInChildren<FuchuRecorderVisual>(true))
        {
            if (existing.gameObject.activeSelf && existing.name == model) return existing;
            if (existing.gameObject.activeSelf) { existing.gameObject.SetActive(false); Destroy(existing.gameObject); }
        }
        var prefab = model == null ? null : Resources.Load<GameObject>("RecorderCharacters/" + model + "Visual");
        if (fallback != null) fallback.enabled = prefab == null;
        if (prefab == null) return null;
        var instance = Instantiate(prefab, actor, false);
        instance.name = model;
        if (fallback != null) instance.transform.localPosition = fallback.transform.localPosition;
        return instance.GetComponent<FuchuRecorderVisual>();
    }

    private void Awake()
    {
        var animator = GetComponentInChildren<Animator>();
        if (animator != null) { animator.applyRootMotion = false; animator.enabled = false; }
        animationPlayer = animator != null ? animator.gameObject.AddComponent<Animation>() : gameObject.AddComponent<Animation>();
        animationPlayer.playAutomatically = false;
        foreach (var clip in clips)
        {
            animationPlayer.AddClip(clip, clip.name);
            animationPlayer[clip.name].wrapMode = clip.name == "Jump" ? WrapMode.ClampForever : WrapMode.Loop;
        }
        foreach (var bone in GetComponentsInChildren<Transform>())
            if (bone.name == "Hips") { hips = bone; hipsRest = bone.localPosition; break; }
        Animate(0f, false, false, true);
        var companion = Resources.Load<GameObject>("RecorderCharacters/MawariVisual");
        if (companion != null) Instantiate(companion, transform, false);
    }

    internal void Animate(float speed, bool sprinting, bool jump, bool grounded)
    {
        animatedFrame = Time.frameCount;
        if (animationPlayer == null) return;
        if (jump) { jumping = true; current = null; }
        else if (grounded) jumping = false;
        string next = jumping ? "Jump" : speed > 0.1f ? (sprinting ? "Run" : "Walk") : "Idle";
        if (next == current || animationPlayer[next] == null) return;
        current = next;
        animationPlayer.CrossFade(next, 0.12f);
    }

    private void LateUpdate()
    {
        if (animatedFrame != Time.frameCount) Animate(0f, false, false, true);
        // The controller supplies jump height. Remove the authored hip lift to avoid doubling it.
        if (hips != null && current == "Jump") hips.localPosition = hipsRest;
    }
}
