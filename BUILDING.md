# 构建发布包

主模组需要 Windows x64、.NET 8 SDK、Lethal Company V81 和 BepInEx 5。编译可选语音包还需要 Visual Studio 2022 的 C++ 桌面开发工具（含 CMake）。

将 BepInEx 的 `BepInEx.dll`、`0Harmony.dll` 放入工程根目录的 `lib/`。

在工程根目录运行：

```powershell
./scripts/build-speech-release.ps1 -GameDir 'D:\Steam\steamapps\common\Lethal Company'
```

默认命令生成不含内置语音组件的主模组发布 ZIP 和 SHA-256 校验文件，输出位于 `dist/`。

仓库 README 使用相对图片路径；打包时自动转换为对应版本的公开图片链接。

- 默认主包提供游戏内语音包下载安装入口。构建独立语音包时运行 `./scripts/build-speech-pack-release.ps1`；若本地 `assets/speech-payload/` 已备齐经验证的标准语音载荷，请加 `-SkipPrepare`（`./scripts/build-speech-pack-release.ps1 -SkipPrepare`）直接复用，避免重新编译覆盖 `assets/speech-payload/V81SpeechWorker.exe`。
- 需要将语音组件随主包分发时，为 `build-speech-release.ps1` 加上 `-IncludeSpeech`（同样可加 `-SkipPrepare` 复用已备齐的 `assets/speech-payload/`）。
- 未加 `-SkipPrepare` 构建语音组件时，会自动编译 C++ 工作程序并下载固定版本的模型、依赖和许可文件，同时校验 SHA-256。
- 可加 `-DistDir './dist/custom-build'` 指定输出目录。主包构建会保护已有的同名 ZIP。

语音包内含 C++ 语音工作程序、离线识别引擎和模型。安装语音包后可离线使用，玩家无需另装 .NET。
