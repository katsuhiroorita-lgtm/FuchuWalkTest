using UnityEngine;

/// <summary>Local cosmetic companion; follows every recorder without network state or colliders.</summary>
[DefaultExecutionOrder(100)]
public sealed class FuchuMawariCompanion : MonoBehaviour
{
    public AnimationClip hoverClip;
    private Transform recorder;
    private Transform shoulder;

    private void Awake()
    {
        recorder = transform.parent;
        foreach (var bone in recorder.GetComponentsInChildren<Transform>())
            // glTF handedness conversion can mirror the authored left/right bone labels.
            if ((bone.name == "right_upper_arm" || bone.name == "left_upper_arm") &&
                (shoulder == null || recorder.InverseTransformPoint(bone.position).x > recorder.InverseTransformPoint(shoulder.position).x))
                shoulder = bone;
        var animator = GetComponentInChildren<Animator>();
        if (animator != null) { animator.applyRootMotion = false; animator.enabled = false; }
        if (animator != null && hoverClip != null)
        {
            var animation = animator.gameObject.AddComponent<Animation>();
            animation.playAutomatically = false;
            animation.AddClip(hoverClip, "HoverIdle");
            animation["HoverIdle"].wrapMode = WrapMode.Loop;
            animation.Play("HoverIdle");
        }
        Follow();
    }

    private void LateUpdate() => Follow();

    private void Follow()
    {
        if (recorder == null) return;
        Vector3 anchor = shoulder != null ? shoulder.position : recorder.TransformPoint(0.25f, 1.2f, 0f);
        // Stay upright beside the shoulder instead of inheriting arm rotations during running.
        transform.SetPositionAndRotation(anchor + recorder.right * 0.28f + recorder.up * 0.55f,
            recorder.rotation);
    }
}
