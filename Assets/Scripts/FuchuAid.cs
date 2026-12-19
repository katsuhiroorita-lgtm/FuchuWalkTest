using System;
using System.IO;
using UnityEngine;

internal enum AidKind : byte { None, Boost, Barrier, Recovery, Slow, Freeze }

internal sealed class FuchuAid
{
    internal const int BottleCount = 300;
    internal const int Total = BottleCount * 2;
    internal const float Duration = 10;
    internal static readonly string[] Names = { "空き", "ブースト", "バリア", "超回復", "DOSアタック", "ハッキング" };
    internal static readonly Color[] Colors = { Color.white, new Color32(41,245,126,255), new Color32(255,58,65,255),
        new Color32(255,221,30,255), new Color32(153,164,178,255), new Color32(12,10,20,255) };
    internal static AidKind Kind(int index) => index < BottleCount ? AidKind.None :
        (AidKind)(1 + (index-BottleCount) % (Names.Length-1));
    internal static double Fraction(int i) => i < 180 ? .1 : i < 270 ? .5 : i < BottleCount ? 1 : 0;
    internal static float Size(int i) => i < 180 ? .45f : i < 270 ? .8f : i < BottleCount ? 1.2f : 1f;

    internal AidKind Held, Effect;
    internal float Remaining;
    private float delay;
    internal bool AutoReady => Held != AidKind.None && delay <= 0;
    internal bool Collect(AidKind kind)
    {
        if (kind == AidKind.None || Held != AidKind.None) return false;
        Held = kind;
        delay = 2;
        return true;
    }
    internal void Clear() { Held = Effect = AidKind.None; Remaining = delay = 0; }
    internal void Tick(float dt)
    {
        if (delay > 0) delay -= dt;
        Remaining = Mathf.Max(0, Remaining-dt);
        if (Remaining == 0) Effect = AidKind.None;
    }
    internal static double Cost(double maximum) => maximum * .1;
    internal bool Use(ref double stamina, double maximum, int self, int mask, FuchuAid[] slots)
    {
        if (Held == AidKind.None || stamina < Cost(maximum)) return false;
        var kind = Held;
        stamina -= Cost(maximum);
        Held = AidKind.None;
        for (int i=0; i<slots.Length; i++)
        {
            bool target = kind == AidKind.Slow ? i != self :
                kind == AidKind.Freeze ? i != self && (mask & (1<<i)) != 0 : i == self;
            if (!target) continue;
            slots[i].Effect = kind;
            slots[i].Remaining = Duration;
        }
        return true;
    }
    internal float Speed(float normal, float walk, float sprint) =>
        Effect == AidKind.Boost ? sprint + FuchuWalkController.MaximumSprintBonus :
        Effect == AidKind.Slow ? walk : Effect == AidKind.Freeze ? 0 : normal;

    internal static bool InNpcView(Transform actor, Vector3 target)
    {
        Vector3 from = actor.position + actor.up*1.3f;
        Vector3 delta = target + actor.up*1.3f - from;
        return Vector3.Dot(actor.forward,delta.normalized) > .65f &&
            !Physics.Raycast(from,delta.normalized,Mathf.Max(0,delta.magnitude-.6f),Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
    }
    internal void Write(BinaryWriter w)
    {
        w.Write((byte)Held); w.Write((byte)Effect); w.Write(Remaining);
    }
    internal void Read(BinaryReader r)
    {
        Held = (AidKind)r.ReadByte(); Effect = (AidKind)r.ReadByte(); Remaining = r.ReadSingle();
        if ((int)Held >= Names.Length || (int)Effect >= Names.Length || !(Remaining >= 0 && Remaining <= Duration))
            throw new InvalidDataException("Invalid aid state");
    }
    internal void CopyFrom(FuchuAid source)
    {
        Held=source.Held; Effect=source.Effect; Remaining=source.Remaining;
    }
}
