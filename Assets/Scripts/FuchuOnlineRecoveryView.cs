using UnityEngine;

/// <summary>Visual-only pickups. All contact decisions and respawns are host-owned.</summary>
public sealed class FuchuOnlineRecoveryView : MonoBehaviour
{
    private FuchuOnlineTerritoryState state;
    private readonly Transform[] visuals = new Transform[FuchuAid.Total];
    private readonly uint[] versions = new uint[FuchuAid.Total];
    private readonly FuchuPickupModels models = new FuchuPickupModels();
    private FuchuWalkController player;
    internal void Bind(FuchuOnlineTerritoryState current, FuchuWalkController localPlayer = null)
    {
        state = current;
        if (localPlayer != null) player = localPlayer;
    }
    private void Update()
    {
        if (state == null || state.Items.Count != FuchuAid.Total) return;
        int created = 0;
        for (int i = 0; i < visuals.Length; i++)
        {
            var item = state.Items[i];
            if (visuals[i] == null)
            {
                if (created >= 25) continue;
                created++;
                var obj = models.Create(i,transform);
                visuals[i] = obj.transform;
                // Apply initial version zero as well (a temporarily unplaced item).
                versions[i] = uint.MaxValue;
            }
            if (versions[i] == item.Version) continue;
            if (versions[i] != uint.MaxValue && visuals[i].gameObject.activeSelf && player != null &&
                player.IsPlaying && (visuals[i].position-player.transform.position).sqrMagnitude <= 16f)
                player.GetComponent<FuchuGameFeedback>()?.Play(FuchuGameFeedback.Cue.Pickup);
            visuals[i].localPosition = item.Position + Vector3.up * (item.Size * 0.5f + 0.15f);
            visuals[i].gameObject.SetActive(item.Active);
            versions[i] = item.Version;
        }
    }
    private void OnDestroy() { models.Dispose(); }
}
