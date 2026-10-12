using UnityEngine;
using UnityEngine.UI;

namespace V81TestChn;

internal static partial class TextPatches
{
    private static void RadiationWarningMainTexturePostfix(Image __instance, ref Texture __result)
    {
        RadiationWarningPlaybackService.LocalizeMainTexture(__instance, ref __result);
    }
}
