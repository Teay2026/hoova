# shared

The files the macOS app (`Sources/`) and the Windows app (`windows/`) share. The bench is the contract between the two versions: given the same inputs, both write the same prompt, byte for byte.

| File | What it holds | Written by |
|---|---|---|
| `instructions.txt` | The instructions given to the model, exactly as `Prompts.instructions` in `Sources/HoovaCore/Prompts.swift`. UTF-8, LF, no final newline. | `reference/generate.sh`, on a Mac |
| `prompts.json` | The reference prompts. For each case of `reference/cases.json`: the exact prompt the Mac writes and, under `gemma`, the same prompt in Gemma 4's chat format with its tokens. Under `splits`: what `Prompts.split` returns for each raw answer. | `reference/generate.sh`, on a Mac |
| `language-names.json` | The English name of each language code, as the Mac writes it in the prompt ("French", "Simplified Chinese"). | `reference/generate.sh`, on a Mac |
| `models.json` | Gemma 4 E4B and E2B: their files on each platform, pinned revisions, sizes and measures. The external providers and their default models. | by hand, from the Mac code and Hugging Face |
| `thresholds.json` | What the bench must reach, and the constants of the behavior, each with the Mac file that keeps it. | by hand, from the Mac code |
| `reference/` | The generator of the first three files, and its inputs (`cases.json`). | by hand |

The Windows app embeds `instructions.txt`, `language-names.json`, `models.json` and `thresholds.json`. Its tests read `prompts.json`. The Mac app does not read `shared/` yet.

## Rules

- Never edit `instructions.txt`, `prompts.json` or `language-names.json` by hand. Change `reference/cases.json`, or the Mac code, then run the generator on a Mac.
- Run the generator again whenever `Prompts.swift`, `Capture.swift` or `ExplanationLanguage.name(of:)` change on the Mac. `prompts.json` keeps the SHA-256 of `Prompts.swift` and `Capture.swift`, as committed, to show when it is out of date.
- Everything here keeps LF line endings (`.gitattributes`): the tests compare bytes.
- A change here is checked on both platforms before it is committed.

## Running the generator

On a Mac with Xcode, in a clone of the repository, with the Mac code committed:

```bash
bash shared/reference/generate.sh
```

It changes no file of the app. It copies `Prompts.swift` and `Capture.swift` into a temporary folder, compiles them with stand-ins for `Grounding` and `ExplanationLanguage` (the passage language comes from the case, the language names from the app's own `name(of:)`), and writes the three files. When Hoova's Gemma 4 tokenizer is on the Mac, at the revision Hoova pins, it then builds swift-transformers, fetched from GitHub at the version of `Package.resolved`, and adds the Gemma 4 format and the tokens.
