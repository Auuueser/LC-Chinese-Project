# Third-Party Licenses And Attribution

This file records third-party content that is bundled or generated into LC Chinese Project releases. LC Chinese Project itself is distributed under the MIT License; see `LICENSE`.

## Bundled Or Generated Font Resources

The runtime package includes the original font and generated TextMeshPro fallback under:

```text
fonts/NotoSansSC-VF.ttf
fonts/NotoSansTC-VF.ttf
fonts/zh-cn-tmp-font
```

The original TTF fonts are loaded dynamically at runtime to avoid Unity AssetBundle version coupling. The generated AssetBundle remains only as a final compatibility fallback. These assets provide Simplified and Traditional Chinese glyph coverage in TextMeshPro UI and are not distributed as standalone font products.

### Noto Sans CJK SC

- Project: Noto Fonts / Noto Sans CJK
- Publisher: Google / Noto project
- License: SIL Open Font License 1.1
- Source: https://github.com/notofonts/noto-cjk
- Notes: The package includes `NotoSansSC-VF.ttf` (SHA-256 `763146584CF0710223441356B4395E279021B0806C196614377A7A0174AE074A`) and a fallback bundle generated from it. The full OFL text is included at `fonts/OFL-1.1.txt`.

### Noto Sans CJK TC

- Project: Noto Fonts / Noto Sans CJK
- Publisher: Google / Noto project
- License: SIL Open Font License 1.1
- Source: https://github.com/notofonts/noto-cjk
- Notes: The package includes `NotoSansTC-VF.ttf` (SHA-256 `AC091CC8CD19E848202AFC8FE6D3809B4526C8FDBDB4BE82DA20C4F785949591`) for Traditional Chinese (`zh-TW`, `zh-HK`, `zh-MO`) glyph coverage in TextMeshPro UI and localized Traditional Chinese texture generation. The full OFL text is included at `fonts/OFL-1.1.txt`.

### Source Han Sans SC / 思源黑体 SC

- Project: Source Han Sans
- Publisher: Adobe
- License: SIL Open Font License 1.1
- Source: https://github.com/adobe-fonts/source-han-sans
- Notes: Source Han Sans is listed as the upstream family related to Noto Sans CJK. Follow the upstream OFL terms when generating or redistributing derived font assets.

## Bundled Emoji Graphics

### Noto Emoji

- Project: Noto Emoji
- Publisher: Google / Noto project
- License: Apache License 2.0 for the PNG image resources used by this project
- Source: https://github.com/googlefonts/noto-emoji/tree/main/png/128
- Notes: The pinned Noto sources for 3,943 supported fully-qualified Unicode Emoji 17.0 entries are reduced into `ChatEmojiAtlas.png` for supported TextMeshPro fields, including chat and terminal displays. The primary artwork is pinned to commit `8998f5dd683424a73e2314a8c1f1e359c19e8742`; twenty-five legacy gendered family sequences use colorful pre-2023 artwork pinned to commit `546287c772cd64dd2a7350a0727bd68c2e4cf759` instead of the later monochrome plaque redesign. Project-denied sequences are excluded before source download, catalog generation and atlas composition. The atlas is not used as a standalone image product and is loaded only for supported UI instances. The full Apache License 2.0 text is included at `licenses/Apache-2.0.txt`.

### Noto Region Flags

- Project: Noto Emoji third-party region flags
- Source: https://github.com/googlefonts/noto-emoji/tree/main/third_party/region-flags
- License status: Public Domain or otherwise copyright-exempt according to the upstream per-flag audit
- Notes: Country and subdivision flag images used by the complete Emoji atlas come from this pinned upstream directory. The upstream notice and exceptions list are included at `licenses/Noto-region-flags-LICENSE.txt`.

## Generated Texture Assets

The runtime package includes project-owned localized UI and prop textures (PNG images alongside precompressed `.bc3` and `.dxt1patch` textures), packaged at runtime under `BepInEx/plugins/V81TestChn/textures/` from the following source-repository directories:

```text
assets/textures/zh-CN/Texture
assets/textures/zh-Hant/Texture
assets/textures/zh-TW/Texture
assets/textures/zh-HK/Texture
```

These localized textures are project-owned assets created from original drawing instructions and Chinese UI wording. Noto Sans SC and Noto Sans TC are used for glyph rasterization; the full OFL text is included at `fonts/OFL-1.1.txt`.

## Traditional Chinese Conversion Dictionaries

### OpenCC (Open Chinese Convert)

- Project: OpenCC
- Publisher: BYVoid / OpenCC contributors
- License: Apache License 2.0
- Source: https://github.com/BYVoid/OpenCC
- Notes: Official OpenCC conversion dictionaries (`STCharacters`, `STPhrases`, `TWPhrases`, `TWVariantsPhrases`, `TWVariants`, `HKPhrases`, `HKVariantsPhrases`, `HKVariants`) are compiled into `translations-source/locales/sc2tc-tables.json` and used offline by `scripts/export-traditional-locales.py` to generate the Traditional Chinese runtime JSONs and compact runtime adaptation tables (`translations-clean/locale-rules.zh-{TW,HK,MO}.json`). The full Apache License 2.0 text is included at `licenses/Apache-2.0.txt`.

## Distribution Checklist

- Include `LICENSE` for LC Chinese Project.
- Include this `THIRD_PARTY_LICENSES.md` file in GitHub and Thunderstore releases.
- Include the full OFL text when distributing the original font or generated TMP font assets.
- Do not distribute generated font assets as standalone font products.
- Do not claim third-party translation, font, or compatibility work as original project authorship.

## Offline Speech Recognition

- sherpa-onnx 1.13.8: [k2-fsa/sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx), Apache 2.0. The Windows x64 native C API library is an unmodified, separate DLL. The C++ worker uses the pinned upstream C API header. Full text: `licenses/sherpa-onnx-Apache-2.0.txt`.
- Paraformer-small INT8 (2024-03-09): Alibaba Group's [Chinese Paraformer model](https://modelscope.cn/models/damo/speech_paraformer_asr_nat-zh-cn-16k-common-vocab8358-tensorflow1/summary), converted to ONNX INT8 by [crazyant](https://modelscope.cn/models/crazyant/speech_paraformer_asr_nat-zh-cn-16k-common-vocab8358-onnx/summary) and distributed with sherpa-onnx metadata by [k2-fsa](https://k2-fsa.github.io/sherpa/onnx/pretrained_models/offline-paraformer/paraformer-models.html). The original model is listed under Apache 2.0; full terms: `licenses/Paraformer-MODEL-LICENSE.txt`. Archive attribution, model name, source chain and SHA-256 hashes are preserved in `source-manifest.json` and `licenses/Paraformer-README.md`.
- ONNX Runtime 1.28.2: Microsoft, MIT. Supplied as an unmodified, separate `onnxruntime.dll` from sherpa-onnx's Windows x64 runtime package. Full text and third-party notices: `licenses/onnxruntime-MIT.txt` and `licenses/onnxruntime-THIRD-PARTY-NOTICES.txt`.

License and provenance paths in this section are relative to the installed `BepInEx/plugins/V81TestChn/speech/` directory (r2modman adds its package-name directory below `BepInEx/plugins/`). The default main package bundles only our small open-source C++ worker (`V81SpeechWorker.exe`, ~146 KB), `worker-source.json`, `source-manifest.json`, and the third-party license notices in `licenses/`. The unmodified upstream `sherpa-onnx` / `onnxruntime` Windows x64 DLLs (`org.k2fsa.sherpa.onnx.runtime.win-x64` 1.13.8 from official NuGet `api.nuget.org`) and Paraformer-small INT8 model (`sherpa-onnx-paraformer-zh-small-2024-03-09.tar.bz2` from official `k2-fsa/sherpa-onnx` GitHub Releases) are opt-in downloaded directly from those official upstream sources with hardcoded SHA-256 verification and stored with their `files.json` inventory in `BepInEx/cache/LC_Chinese_Project/speech-v1/` so they persist across future mod updates—with no external download from the author's GitHub, no extra .NET installation, and no sign-in. The two native inference DLLs have no CLR entry and are skipped by BepInEx plugin discovery; inference runs in a separate process, and no speech file uses the `.mm.dll` patch suffix. Local development builds made with `-IncludeSpeech` bundle the same verified speech payload directly under `BepInEx/plugins/V81TestChn/speech/`.
