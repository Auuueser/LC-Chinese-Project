using System.Collections.Generic;
using UnityEngine;

namespace V81TestChn;

internal sealed class LocalizedItemMaterial
{
    private static readonly string[] TextureProperties = { "_MainTex", "_BaseColorMap" };
    internal readonly int Slot;
    internal readonly Material Original;
    internal readonly Material Clone;

    internal LocalizedItemMaterial(int slot, Material original, Material clone)
    {
        Slot = slot;
        Original = original;
        Clone = clone;
    }

    internal void ReplaceTexture(Texture2D previous, Texture2D? next)
    {
        if (Clone == null || Original == null) return;
        foreach (var property in TextureProperties)
            if (Clone.HasProperty(property) && Clone.GetTexture(property) == previous)
                Clone.SetTexture(property, next != null ? next : Original.GetTexture(property));
        if (Clone.mainTexture == previous)
            Clone.mainTexture = next != null ? next : Original.mainTexture;
    }

    internal static void Restore(Renderer renderer, List<LocalizedItemMaterial> localized)
    {
        var materials = renderer.sharedMaterials;
        bool changed = false;
        foreach (var item in localized)
        {
            if (item.Slot >= materials.Length || materials[item.Slot] != item.Clone) continue;
            materials[item.Slot] = item.Original;
            changed = true;
        }
        if (changed) renderer.sharedMaterials = materials;
    }
}
