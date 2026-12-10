# 构建发布包

主模组需要 Windows x64、.NET 8 SDK、Lethal Company V81 和 BepInEx 5。重新编译 C++ 语音工作程序还需要 Visual Studio 2022 的 C++ 桌面开发工具（含 CMake）。

将 BepInEx 的 `BepInEx.dll`、`0Harmony.dll` 放入工程根目录的 `lib/`。

在工程根目录运行：

```powershell
./scripts/build-speech-release.ps1 -GameDir 'D:\Steam\steamapps\common\Lethal Company'
```

默认命令生成主模组发布 ZIP 和 SHA-256 校验文件，输出位于 `dist/`。默认主包内置约 146 KB 的开源 `V81SpeechWorker.exe`、溯源清单及第三方许可文件，不内置体积较大的推理引擎 DLL（`onnxruntime.dll`、`sherpa-onnx-c-api.dll`）和语音模型。

仓库 README 使用相对图片路径；打包时自动转换为对应版本的公开图片链接。

- 默认主包提供游戏内按需安装入口：启用后直接从官方上游源（NuGet `api.nuget.org` 的 `org.k2fsa.sherpa.onnx.runtime.win-x64` 1.13.8 与 `k2-fsa/sherpa-onnx` 官方 Release 的 `sherpa-onnx-paraformer-zh-small-2024-03-09.tar.bz2`）下载未经修改的推理引擎和 Paraformer-small INT8 模型，经硬编码 SHA-256 校验后缓存至 `BepInEx/cache/LC_Chinese_Project/speech-v1/`（跨模组更新保留，支持一键卸载）。
- 本地开发或测试需要构建完整离线语音包时，为 `build-speech-release.ps1` 加上 `-IncludeSpeech`；若本地 `assets/speech-payload/` 已备齐经验证的标准载荷，可同时加 `-SkipPrepare` 直接复用，避免重新编译覆盖 `assets/speech-payload/V81SpeechWorker.exe`。
- 未加 `-SkipPrepare` 构建语音组件时，会自动编译 C++ 工作程序并从官方上游下载固定版本的模型、依赖和许可文件，同时校验 SHA-256。
- 可加 `-DistDir './dist/custom-build'` 指定输出目录。主包构建会保护已有的同名 ZIP。

离线语音功能由主包内置的开源 C++ 语音工作程序配合按需缓存的官方离线推理引擎和模型运行。完成缓存后即可完全离线使用，玩家无需另装 .NET 或登录账号。
