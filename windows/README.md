# Hoova for Windows

Hoova for Windows 11, on the [Microsoft Store](https://apps.microsoft.com/detail/9PKNWZ7WTR46). It's the same app as on the Mac: point at a word, or select a sentence, then tap Ctrl twice, and read what it means right there.

## Build it yourself

You need:

- Windows 11, on x64 or ARM64;
- the .NET 10 SDK;
- Visual Studio 2026 with the WinUI application development and Desktop development with C++ workloads (the C++ tools link the Native AOT builds);
- the Windows SDK 10.0.26100;
- llama.cpp b12359's Windows builds, outside this repository. `Hoova/Hoova.csproj` looks for them in `%USERPROFILE%\HoovaDev\llama.cpp\b12359` (x64) and `…\b12359-arm64` (ARM64): set `LlamaCppDir` or `LlamaCppArm64Dir` to use other folders.

```powershell
dotnet build windows\Hoova\Hoova.csproj -c Debug -p:Platform=x64
cd windows\Hoova
dotnet run -c Debug -p:Platform=x64
dotnet test ..\HoovaCore.Tests
```

On first launch, Hoova asks which AI to use. Its built-in AI, Gemma 4, is a one-time download from Hugging Face: 2.8 GB for E2B, or 4.6 GB for E4B. With your own provider (OpenAI, Anthropic, Gemini or Mistral) or Ollama, there's nothing to download.

## How it's built

- C# and .NET 10, WinUI 3 (Windows App SDK), packaged as MSIX, and compiled ahead of time (Native AOT) for its releases.
- `Hoova/`: the app. The double tap is read as raw input; the word comes from UI Automation, or from the screen around the cursor (Windows OCR, on the PC), or from a Ctrl+C that puts your clipboard back right after.
- `HoovaCore/`: the logic, with no interface. The prompt is the Mac's, byte for byte: the tests check it against `../shared/`. It also holds the language, the local model through llama.cpp's `llama-server` (on 127.0.0.1 only), and the providers.
- `HoovaCore.Tests/`: the tests.
- `../shared/`: what the Mac and Windows versions share.

The licenses of the components Hoova ships with are in `Hoova/Licenses.txt`, and listed in "About Hoova". Hoova's name, logo, mascot and icons are not under the MIT license: see [TRADEMARKS.md](../TRADEMARKS.md).
