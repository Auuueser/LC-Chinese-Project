# fonts

放置中文原始字体和旧版 TMP 字体 AssetBundle 兜底资源。

3.2.9 起支持在 `fonts` 中放入任意文件名的 TTF/OTF/TTC 字体，并通过 LethalConfig 的 `ChineseFont` 下拉框选择、应用和实时切换。启动及重新打开模组配置时扫描文件，cfg 的可选值同步更新；选择“默认字体”恢复原有加载顺序。v3.4.0 按当前语言区域校验字形覆盖：无效或缺少对应简体/繁體中文字形的字体会被拒绝。

默认加载顺序：

- 简体中文（`zh-CN`）：

```text
fonts/NotoSansSC-VF.ttf
系统中文字体
fonts/zh-cn-tmp-font（旧版最终兜底）
```

- 繁體中文（`zh-TW` / `zh-HK` / `zh-MO`）：

```text
fonts/NotoSansTC-VF.ttf
系统繁體中文字体（微軟正黑體 / 細明體等）
fonts/NotoSansSC-VF.ttf
fonts/zh-cn-tmp-font（旧版最终兜底）
```

插件优先从随包 TTF 动态创建 `TMP_FontAsset`，避免 AssetBundle 与 Unity 运行时版本耦合。候选字体必须通过代表性中文字形验证才会注册为 fallback。

## 字符集

`fonts/zh-cn-charset.txt` 记录用于 Unity TextMeshPro Font Asset Creator 的 Custom Characters 字符集，覆盖中文运行时译文（`translations-clean/zh-CN.runtime.json`）所需常用汉字、ASCII 与常用中文标点。当前仓库已随附预生成的旧版兜底资源 `fonts/zh-cn-tmp-font`，正常运行时插件会优先直接加载随包 TTF（`NotoSansSC-VF.ttf` / `NotoSansTC-VF.ttf`）。

## 授权

随包 `NotoSansSC-VF.ttf`、`NotoSansTC-VF.ttf` 及旧 `zh-cn-tmp-font` 均源自 Google Noto CJK（Noto Sans SC / Noto Sans TC），采用 SIL Open Font License 1.1。发布时必须同时附带 `fonts\OFL-1.1.txt` 和 `THIRD_PARTY_LICENSES.md`。

当前原始字体：

```text
fonts/NotoSansSC-VF.ttf
SHA-256: 763146584CF0710223441356B4395E279021B0806C196614377A7A0174AE074A

fonts/NotoSansTC-VF.ttf
Size: 11,942,800 bytes (11.39 MB)
Source: https://raw.githubusercontent.com/notofonts/noto-cjk/main/Sans/Variable/TTF/Subset/NotoSansTC-VF.ttf
License: SIL Open Font License 1.1 (fonts/OFL-1.1.txt)
SHA-256: AC091CC8CD19E848202AFC8FE6D3809B4526C8FDBDB4BE82DA20C4F785949591
```

更多第三方字体与资源授权说明见 `THIRD_PARTY_LICENSES.md`。
