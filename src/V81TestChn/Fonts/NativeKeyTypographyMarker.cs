using TMPro;
using UnityEngine;

namespace V81TestChn;

// Unity copies these references with the key-label prefab, before Awake/OnEnable.
// Its one-time Awake is a backup; it never processes input or frames.
[DisallowMultipleComponent]
internal sealed class NativeKeyTypographyMarker : MonoBehaviour
{
    public TMP_Text? Target;
    public TMP_FontAsset? OriginalFont;
    public Material? OriginalMaterial;
    public float OriginalFontSize;
    public bool OriginalAutoSizing;

    private void Awake()
    {
        // The TMP Awake hook also reads this marker; Unity callback order is not assumed.
        NativeKeyFontService.Protect(Target);
    }
}
