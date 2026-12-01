#!/bin/bash
# Writes the reference files of shared/ from the macOS app's own prompt code. Run it on a Mac with Xcode, from
# anywhere in the repository:
#
#   bash shared/reference/generate.sh
#
# It changes no file of the app. It copies Sources/HoovaCore/Prompts.swift and Capture.swift into a temporary
# folder, compiles them with stand-ins for Grounding and ExplanationLanguage, and writes shared/instructions.txt,
# shared/prompts.json and shared/language-names.json from shared/reference/cases.json.
# Then, when Hoova's Gemma 4 tokenizer is on this Mac, it adds each prompt in Gemma 4's chat format, with its
# tokens. That second step builds swift-transformers, at the version of Package.resolved, fetched from GitHub.
set -euo pipefail

root=$(cd "$(dirname "$0")/../.." && pwd)
cd "$root"
core=Sources/HoovaCore
here=shared/reference

for file in "$core/Prompts.swift" "$core/Capture.swift" "$core/ExplanationLanguage.swift"; do
  if [ ! -f "$file" ]; then
    echo "Missing $file: run this script inside the Hoova repository." >&2
    exit 1
  fi
  if ! git diff --quiet HEAD -- "$file"; then
    echo "$file has changes that are not committed: the references must come from committed code." >&2
    exit 1
  fi
done

work=$(mktemp -d "${TMPDIR:-/tmp}/hoova-references.XXXXXX")
src="$work/Sources/References"
mkdir -p "$src"
echo "Temporary folder, left in place: $work"
cp "$core/Prompts.swift" "$core/Capture.swift" "$src/"
cp "$here/Generate.swift" "$src/main.swift"

# The stand-ins. Grounding carries the definitions a case gives. ExplanationLanguage takes the passage language from
# the case, so that the references do not depend on the language recognizer, and names languages with the app's own
# name(of:), copied from ExplanationLanguage.swift.
name=$(awk 'index($0, "static func name(of code: String) -> String {") { on = 1 } on { print } on && $0 == "    }" { exit }' \
  "$core/ExplanationLanguage.swift")
if [ -z "$name" ]; then
  echo "name(of:) is not in $core/ExplanationLanguage.swift any more: generate.sh needs an update." >&2
  exit 1
fi
{
  printf '%s\n' 'import Foundation' '' \
    'struct Grounding {' '    var fromDocument: String?' '    var fromDictionary: String?' '}' '' \
    'enum ExplanationLanguage {' '    nonisolated(unsafe) static var passageLanguage: String?' '' \
    '    static func passage(of capture: Capture) -> String? { passageLanguage }' ''
  printf '%s\n' "$name"
  printf '%s\n' '}'
} > "$src/Stubs.swift"

echo
echo "1/2 The prompts, from the Mac's code"
xcrun swiftc -swift-version 5 -module-name References -o "$work/references" \
  "$src/main.swift" "$src/Prompts.swift" "$src/Capture.swift" "$src/Stubs.swift"
"$work/references" "$here/cases.json" shared "$root"

echo
echo "2/2 The Gemma 4 format, with the Mac's tokenizer"
# The tokenizer files of the Gemma 4 revision Hoova pins (LocalChoice.revision): the same for E4B and E2B.
tokenizer_sha=cc8d3a0ce36466ccc1278bf987df5f71db1719b9ca6b4118264f45cb627bfe0f
config_sha=080d9e1aff284e2f6043889cd05367966f7c7b80e025fbc0b06745e218158656
template_sha=2f1b4d75d067bae3fe44e676721c7f077d243bc007156cb9c2f8b5836613d082
sha() { shasum -a 256 "$1" | cut -d ' ' -f 1; }
model=""
for folder in \
  "$HOME/Library/Application Support/Hoova/Modèles/mlx-community--gemma-4-e4b-it-4bit" \
  "$HOME/Library/Application Support/Hoova/Modèles/mlx-community--gemma-4-e2b-it-4bit" \
  "$HOME/.cache/huggingface/hub/models--mlx-community--gemma-4-e4b-it-4bit/snapshots/475b9088d29754a3379866cf5aeb6b41acd313c2"; do
  if [ -f "$folder/tokenizer.json" ] && [ -f "$folder/tokenizer_config.json" ] && [ -f "$folder/chat_template.jinja" ] \
    && [ "$(sha "$folder/tokenizer.json")" = "$tokenizer_sha" ] \
    && [ "$(sha "$folder/tokenizer_config.json")" = "$config_sha" ] \
    && [ "$(sha "$folder/chat_template.jinja")" = "$template_sha" ]; then
    model=$folder
    break
  fi
done
if [ -z "$model" ]; then
  echo "  Skipped: Hoova's Gemma 4 tokenizer, at the revision Hoova pins, is not on this Mac."
else
  pin() {
    awk -v id="$1" '$0 ~ "\"identity\" : \"" id "\"" { found = 1 }
      found && $1 == "\"version\"" { gsub(/[",]/, "", $3); print $3; exit }' Package.resolved
  }
  transformers=$(pin swift-transformers)
  jinja=$(pin swift-jinja)
  if [ -z "$transformers" ] || [ -z "$jinja" ]; then
    echo "swift-transformers or swift-jinja is not in Package.resolved: generate.sh needs an update." >&2
    exit 1
  fi
  cat > "$work/Package.swift" <<EOF
// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "References",
    platforms: [.macOS("27.0")],
    dependencies: [
        .package(url: "https://github.com/huggingface/swift-transformers", exact: "$transformers"),
        .package(url: "https://github.com/huggingface/swift-jinja.git", exact: "$jinja"),
    ],
    targets: [
        .executableTarget(
            name: "References",
            dependencies: [
                .product(name: "Tokenizers", package: "swift-transformers"),
                .product(name: "Jinja", package: "swift-jinja"),
            ],
            swiftSettings: [.swiftLanguageMode(.v5)]
        )
    ]
)
EOF
  echo "  Tokenizer: $model"
  echo "  Building swift-transformers $transformers and swift-jinja $jinja, fetched from GitHub (a few minutes)…"
  if ! swift build --package-path "$work" -c release > "$work/build.log" 2>&1; then
    tail -n 30 "$work/build.log"
    echo "The build failed: shared/ keeps the files of step 1. Full log: $work/build.log" >&2
    exit 1
  fi
  bin=$(swift build --package-path "$work" -c release --show-bin-path)
  "$bin/References" "$here/cases.json" shared "$root" "$model"
fi

echo
echo "Done. What changed in shared/:"
git status --short -- shared
