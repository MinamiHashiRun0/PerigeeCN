#nullable enable
using System;
using System.Numerics;
using System.Reflection;

namespace ICE;

// A temporary lease on one field. Never retain a plugin instance across reloads.
internal sealed class CnMacroSwitch
{
    private WeakReference<object>? target;
    private bool original, last;
    private long? emptySince;

    internal static bool Nearby(ulong self, ulong other, Vector3 position, Vector3 candidate, int radius) =>
        self != other && Vector3.DistanceSquared(position, candidate) <= radius * radius;

    // Only classify as obstructed when both sample heights are blocked in both directions.
    internal static bool ClearPath(Vector3 a, Vector3 b, Func<Vector3, Vector3, float, bool> blocked)
    {
        var delta = b - a;
        float length = delta.Length();
        if (!float.IsFinite(length) || length <= 0.5f) return true;
        var direction = delta / length;
        bool Open(float height)
        {
            var offset = Vector3.UnitY * height;
            return !blocked(a + offset, direction, length - 0.05f) || !blocked(b + offset, -direction, length - 0.05f);
        }
        return Open(1.65f) || Open(0.85f);
    }

    private static FieldInfo Flag(object config)
    {
        var field = config.GetType().GetField("ReplicateMacroDelay", BindingFlags.Instance | BindingFlags.Public);
        if (field == null || field.FieldType != typeof(bool) || field.IsInitOnly)
            throw new MissingFieldException("Artisan.ReplicateMacroDelay");
        return field;
    }

    internal bool Apply(object config, int count, long now)
    {
        if (target == null || !target.TryGetTarget(out var current) || !ReferenceEquals(current, config))
        {
            Restore();
            original = last = (bool)Flag(config).GetValue(config)!;
            target = new(config);
        }
        if (count > 0) emptySince = null;
        else emptySince ??= now;
        var field = Flag(config);
        bool value = (bool)field.GetValue(config)!;
        bool desired = count > 0 || (now - emptySince.GetValueOrDefault() < 2000 && last);
        if (value != desired) field.SetValue(config, desired);
        return last = desired;
    }

    internal void Restore()
    {
        var previous = target;
        target = null;
        emptySince = null;
        if (previous == null || !previous.TryGetTarget(out var config)) return;
        var field = Flag(config);
        if (original != last && (bool)field.GetValue(config)! == last) field.SetValue(config, original);
    }
}
