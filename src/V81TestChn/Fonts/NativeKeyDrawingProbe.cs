using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace V81TestChn;

// Read-only, bounded evidence at the actual CanvasRenderer, after UI rebuilds.
// Nothing runs while this page is closed, and no fonts/materials/meshes are changed.
internal sealed class NativeKeyDrawingProbe : MonoBehaviour
{
    private const int MaxOpens = 3;
    private IReadOnlyList<TMP_Text>? _labels;
    private readonly List<Vector3> _vertices = new(16);
    private readonly List<Vector2> _uv = new(16);
    private int _opens;
    private int _scheduledFrame = -1;
    private bool _failed;

    internal static void Schedule(Component container, IReadOnlyList<TMP_Text> labels)
    {
        if (!InputUtilsKeybindLocalizationService.DiagnosticsEnabled ||
            container == null || container.transform.lossyScale.sqrMagnitude < 0.00000001f) return;
        var probe = container.GetComponent<NativeKeyDrawingProbe>();
        if (probe == null) probe = container.gameObject.AddComponent<NativeKeyDrawingProbe>();
        if (!probe.isActiveAndEnabled || probe._failed || probe._opens >= MaxOpens || probe._scheduledFrame == Time.frameCount) return;
        probe._scheduledFrame = Time.frameCount;
        probe.StopAllCoroutines();
        probe._labels = labels;
        probe.StartCoroutine(probe.Observe(++probe._opens));
    }

    private IEnumerator Observe(int open)
    {
        Capture(open, "open");
        if (_failed) yield break;
        yield return null;
        Capture(open, "frame1");
        if (_failed) yield break;
        yield return null;
        yield return null;
        Capture(open, "frame3");
    }

    private void Capture(int open, string phase)
    {
        if (Plugin.IsRuntimeShuttingDown || _labels == null) return;
        try
        {
            for (var i = 0; i < Math.Min(6, _labels.Count); i++)
                if (_labels[i] is TextMeshProUGUI text && text != null && UiTextRoleRegistry.IsPhysicalKey(text))
                    CaptureLabel(text, open, phase);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"InputUtils drawing probe skipped: {ex.GetType().Name}: {ex.Message}");
            _failed = true;
            StopAllCoroutines();
        }
    }

    private void CaptureLabel(TextMeshProUGUI text, int open, string phase)
    {
        var info = text.textInfo;
        var source = text.text;
        if (string.IsNullOrEmpty(source) || info == null || info.characterCount != source.Length ||
            info.characterInfo.Length < source.Length) return;
        for (var i = 0; i < source.Length; i++) if (info.characterInfo[i].character != source[i]) return;
        var character = info.characterInfo[0];
        var slot = character.materialReferenceIndex;
        var renderer = text.canvasRenderer;
        var submeshes = text.GetComponentsInChildren<TMP_SubMeshUI>(true);
        if (slot > 0 && slot < info.meshInfo.Length)
        {
            renderer = null;
            foreach (var sub in submeshes)
                if (sub != null && sub.mesh == info.meshInfo[slot].mesh) { renderer = sub.canvasRenderer; break; }
        }
        var material = renderer != null && renderer.materialCount > 0 ? renderer.GetMaterial(0) : null;
        var glyph = character.textElement?.glyph;
        var atlas = character.fontAsset?.atlasTexture;
        var texture = material != null && material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        var uploaded = "pending";
        var glyphUv = "pending";
        var uvBounds = "pending";
        var geometry = "pending";
        if (slot >= 0 && slot < info.meshInfo.Length && character.isVisible && renderer != null)
        {
            var data = info.meshInfo[slot];
            var vi = character.vertexIndex;
            if (data.vertices != null && data.uvs0 != null && vi >= 0 &&
                vi + 3 < data.vertices.Length && vi + 3 < data.uvs0.Length)
            {
                var uploadedMesh = renderer.GetMesh();
                _vertices.Clear(); _uv.Clear();
                if (uploadedMesh != null) { uploadedMesh.GetVertices(_vertices); uploadedMesh.GetUVs(0, _uv); }
                if (vi + 3 < _vertices.Count && vi + 3 < _uv.Count)
                {
                    var same = true;
                    for (var j = vi; j <= vi + 3; j++)
                        same &= (_vertices[j] - data.vertices[j]).sqrMagnitude < 0.000001f &&
                            (_uv[j] - data.uvs0[j]).sqrMagnitude < 0.00000001f;
                    uploaded = same ? "match" : "DIFFERENT";
                }
                var min = data.uvs0[vi]; var max = min;
                for (var j = vi + 1; j <= vi + 3; j++) { min = Vector2.Min(min, data.uvs0[j]); max = Vector2.Max(max, data.uvs0[j]); }
                uvBounds = $"{F(min.x)},{F(min.y)}..{F(max.x)},{F(max.y)}";
                geometry = $"{F(data.vertices[vi].x)},{F(data.vertices[vi].y)}..{F(data.vertices[vi + 2].x)},{F(data.vertices[vi + 2].y)}";
                if (glyph != null && character.fontAsset != null)
                {
                    var rect = glyph.glyphRect;
                    glyphUv = NativeKeyDrawingCheck.ContainsGlyphCenter(min.x, min.y, max.x, max.y,
                        rect.x, rect.y, rect.width, rect.height, character.fontAsset.atlasWidth, character.fontAsset.atlasHeight)
                        ? "centerInside" : "CENTER_OUTSIDE";
                }
            }
        }
        var rectText = glyph == null ? "none" : $"{glyph.glyphRect.x},{glyph.glyphRect.y},{glyph.glyphRect.width},{glyph.glyphRect.height}";
        var peers = text.transform.parent != null ? text.transform.parent.GetComponentsInChildren<TMP_Text>(true) : text.gameObject.GetComponents<TMP_Text>();
        var peerDescription = new StringBuilder();
        foreach (var peer in peers)
            if (peer != null && peer.isActiveAndEnabled)
                peerDescription.Append(Id(peer)).Append(':').Append(peer.text.Substring(0, Math.Min(16, peer.text.Length)))
                    .Append(':').Append(Id(peer.font)).Append('|');
        var imageDescription = new StringBuilder();
        if (text.transform.parent != null)
            foreach (var image in text.transform.parent.GetComponentsInChildren<Image>(true))
                if (image != null && image.isActiveAndEnabled)
                    imageDescription.Append(Id(image)).Append(':').Append(Id(image.sprite)).Append('|');
        var activeSubmeshes = 0;
        foreach (var sub in submeshes) if (sub != null && sub.isActiveAndEnabled) activeSubmeshes++;
        Plugin.Log.LogInfo($"InputUtils key drawing: page={GetInstanceID()}; open={open}; phase={phase}; " +
            $"key={source.Substring(0, Math.Min(16, source.Length))}; label={text.GetInstanceID()}; path={Path(text.transform)}; " +
            $"font={Id(character.fontAsset)}; glyph={glyph?.index}; rect={rectText}; slot={slot}; " +
            $"meshSlots={info.materialCount}; atlas={Id(atlas)}; atlasSize={atlas?.width}x{atlas?.height}; " +
            $"atlasMatch={(atlas == null || texture == null ? "pending" : atlas == texture ? "native" : "FOREIGN")}; " +
            $"renderer={Id(renderer)}; material={Id(material)}; shader={material?.shader?.name}; texture={Id(texture)}; " +
            $"uv={uvBounds}; glyphUv={glyphUv}; upload={uploaded}; fontSize={F(text.fontSize)}; " +
            $"geometry={geometry}; transformScale={text.transform.lossyScale}; " +
            $"style={text.fontStyle}; weight={text.fontWeight}; active={text.isActiveAndEnabled}; culled={renderer?.cull}; " +
            $"peerTexts={peers.Length}; peers=[{peerDescription}]; images=[{imageDescription}]; activeSubmeshes={activeSubmeshes}; materialState={MaterialState(material)}");
    }

    private static string MaterialState(Material? material)
    {
        if (material == null) return "pending";
        var value = new StringBuilder();
        foreach (var property in new[] { "_TextureWidth", "_TextureHeight", "_GradientScale", "_FaceDilate", "_OutlineWidth", "_WeightNormal", "_WeightBold", "_Sharpness", "_ScaleRatioA" })
            if (material.HasProperty(property)) value.Append(property).Append('=').Append(F(material.GetFloat(property))).Append(',');
        value.Append("scale=").Append(material.mainTextureScale).Append(",offset=").Append(material.mainTextureOffset);
        value.Append(",keywords=").Append(string.Join("|", material.shaderKeywords));
        return value.ToString();
    }

    private static string Path(Transform transform)
    {
        var path = transform.name;
        for (var parent = transform.parent; parent != null; parent = parent.parent) path = parent.name + "/" + path;
        return path;
    }
    private static string F(float value) => value.ToString("0.######", CultureInfo.InvariantCulture);
    private static string Id(UnityEngine.Object? value) => value == null ? "none" : value.name + "#" + value.GetInstanceID();
    private void OnDisable() => StopAllCoroutines();
    private void OnDestroy() { StopAllCoroutines(); _labels = null; }
}
