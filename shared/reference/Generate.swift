// The reference generator of shared/. It writes instructions.txt, prompts.json and language-names.json from the
// macOS app's own prompt code: generate.sh compiles it on a Mac together with copies of
// Sources/HoovaCore/Prompts.swift and Capture.swift, and with stand-ins for Grounding and ExplanationLanguage.
// Run generate.sh, not this file.
//
// Usage: References <cases.json> <output folder> <repository root> [Gemma 4 model folder]
//
// With the model folder, and when built with swift-transformers (the second step of generate.sh), it also writes
// each prompt in Gemma 4's chat format, with its tokens, exactly as the Mac's tokenizer writes them.

import CryptoKit
import Foundation

#if canImport(Tokenizers)
    import Tokenizers
#endif

enum Reference {
    /// A case of reference/cases.json, then of prompts.json. An absent field is nil.
    struct Case: Codable {
        var id: String
        var note: String?
        var term: String
        var context: String
        var title: String?
        var beginning: String?
        var before: String?
        var after: String?
        var fromDocument: String?
        var fromDictionary: String?
        /// The language of the passage as the language recognizer gives it; nil when it does not recognize it.
        var passageLanguage: String?
        var answerLanguage: String
        var budget: Int
        /// Written here: the exact prompt of `Prompts.prompt`.
        var prompt: String?
        /// Written here when the Gemma 4 tokenizer is given.
        var gemma: Gemma?
    }

    struct Gemma: Codable {
        /// The instructions and the prompt in Gemma 4's chat format, decoded from the tokens.
        var text: String
        /// What the model reads, BOS included: token ids separated by spaces.
        var tokens: String
    }

    struct Input: Codable {
        var cases: [Case]
        var splits: [String]
    }

    struct Split: Codable {
        var raw: String
        var text: String
        var uncertain: Bool
    }

    struct GemmaFormat: Codable {
        var model: String
        var tokenizerSHA256: String
        var chatTemplateSHA256: String
        /// The tokens every prompt starts with, BOS and instructions included: what the Mac keeps in its
        /// instructions cache (`InstructionsCache` in Sources/HoovaCore/Explainer.swift).
        var sharedPrefixTokens: Int
    }

    struct PromptsFile: Codable {
        var about: String
        var macOS: String
        /// SHA-256 of the Mac files these references come from, as committed (LF line endings).
        var sources: [String: String]
        var instructions: String
        var gemmaFormat: GemmaFormat?
        var cases: [Case]
        var splits: [Split]
    }

    struct LanguageNamesFile: Codable {
        var about: String
        var macOS: String
        var names: [String: String]
    }

    struct Failure: Error, CustomStringConvertible {
        let description: String
    }

    static func sha256(_ data: Data) -> String {
        SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
    }

    static func run(_ arguments: [String]) async throws {
        guard arguments.count >= 4 else {
            throw Failure(description: "Usage: References <cases.json> <output folder> <repository root> [model folder]")
        }
        let input = try JSONDecoder().decode(Input.self, from: Data(contentsOf: URL(fileURLWithPath: arguments[1])))
        let output = URL(fileURLWithPath: arguments[2], isDirectory: true)
        let root = URL(fileURLWithPath: arguments[3], isDirectory: true)
        let modelFolder = arguments.count > 4 ? URL(fileURLWithPath: arguments[4], isDirectory: true) : nil
        let version = ProcessInfo.processInfo.operatingSystemVersion
        let macOS = "\(version.majorVersion).\(version.minorVersion).\(version.patchVersion)"

        // The prompts, from the app's own code.
        var cases = input.cases
        var ids = Set<String>()
        for index in cases.indices {
            let item = cases[index]
            guard ids.insert(item.id).inserted else { throw Failure(description: "Two cases are named \(item.id).") }
            var capture = Capture(term: item.term, context: item.context)
            capture.title = item.title
            capture.beginning = item.beginning
            capture.before = item.before
            capture.after = item.after
            ExplanationLanguage.passageLanguage = item.passageLanguage
            let grounding = Grounding(fromDocument: item.fromDocument, fromDictionary: item.fromDictionary)
            cases[index].prompt = Prompts.prompt(
                for: capture, grounding: grounding, language: item.answerLanguage, budget: item.budget)
            cases[index].gemma = nil
        }
        ExplanationLanguage.passageLanguage = nil
        let splits = input.splits.map { raw -> Split in
            let (text, uncertain) = Prompts.split(raw)
            return Split(raw: raw, text: text, uncertain: uncertain)
        }
        let format = try await addGemma(to: &cases, modelFolder: modelFolder)

        var sources: [String: String] = [:]
        for path in ["Sources/HoovaCore/Prompts.swift", "Sources/HoovaCore/Capture.swift"] {
            sources[path] = try sha256(Data(contentsOf: root.appending(path: path)))
        }

        // The English name of every language code macOS knows, as the prompt writes it.
        var codes = Set(Locale.LanguageCode.isoLanguageCodes.map(\.identifier))
        codes.formUnion(["zh-Hans", "zh-Hant"])
        for item in cases {
            codes.insert(item.answerLanguage)
            if let passage = item.passageLanguage { codes.insert(passage) }
        }
        var names: [String: String] = [:]
        for code in codes {
            let name = ExplanationLanguage.name(of: code)
            if name != code { names[code] = name }
        }

        try FileManager.default.createDirectory(at: output, withIntermediateDirectories: true)
        try Data(Prompts.instructions.utf8).write(to: output.appending(path: "instructions.txt"))
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        var prompts = try encoder.encode(
            PromptsFile(
                about: "Written on a Mac by shared/reference/generate.sh, never by hand. For each case: the prompt "
                    + "the macOS app writes (Sources/HoovaCore/Prompts.swift), and with gemma, the same prompt in "
                    + "Gemma 4's chat format with its tokens. splits: what Prompts.split returns for each raw answer.",
                macOS: macOS, sources: sources, instructions: Prompts.instructions, gemmaFormat: format, cases: cases,
                splits: splits))
        prompts.append(0x0A)
        try prompts.write(to: output.appending(path: "prompts.json"))
        var languages = try encoder.encode(
            LanguageNamesFile(
                about: "Written on a Mac by shared/reference/generate.sh, never by hand. The English name of each "
                    + "language code, as the macOS app writes it in the prompt (ExplanationLanguage.name).",
                macOS: macOS, names: names))
        languages.append(0x0A)
        try languages.write(to: output.appending(path: "language-names.json"))

        print("  instructions.txt: \(Prompts.instructions.count) characters")
        print("  prompts.json: \(cases.count) cases, \(splits.count) answers to split")
        if let format {
            print("  Gemma 4 format: yes, \(format.sharedPrefixTokens) tokens shared by every prompt")
        }
        print("  language-names.json: \(names.count) languages")
    }

    /// Each prompt in Gemma 4's chat format, as `Explainer.tokens` writes it on the Mac: the tokenizer of
    /// swift-transformers, through mlx-swift-lm's bridge, which passes no tools and no extra context.
    static func addGemma(to cases: inout [Case], modelFolder: URL?) async throws -> GemmaFormat? {
        #if canImport(Tokenizers)
            guard let modelFolder else { return nil }
            let tokenizer = try await AutoTokenizer.from(modelFolder: modelFolder)
            func tokens(_ user: String) throws -> [Int] {
                let messages: [Message] = [
                    ["role": "system", "content": Prompts.instructions],
                    ["role": "user", "content": user],
                ]
                return try tokenizer.applyChatTemplate(messages: messages, tools: nil, additionalContext: nil)
            }
            for index in cases.indices {
                let ids = try tokens(cases[index].prompt ?? "")
                let text = tokenizer.decode(tokens: ids, skipSpecialTokens: false)
                guard tokenizer.encode(text: text, addSpecialTokens: false) == ids else {
                    throw Failure(description: "Case \(cases[index].id): the decoded text does not give back the same tokens.")
                }
                cases[index].gemma = Gemma(text: text, tokens: ids.map { String($0) }.joined(separator: " "))
            }
            // As `InstructionsCache` does: the tokens shared by titles that start differently.
            let probes = try ["a", "b", "", "("].map { try tokens(Prompts.probe($0)) }
            let shared = probes.map { probe in zip(probes[0], probe).prefix { $0 == $1 }.count }.min() ?? 0
            let tokenizerFile = try Data(contentsOf: modelFolder.appending(path: "tokenizer.json"))
            let templateFile = try Data(contentsOf: modelFolder.appending(path: "chat_template.jinja"))
            return GemmaFormat(
                model: modelFolder.lastPathComponent, tokenizerSHA256: sha256(tokenizerFile),
                chatTemplateSHA256: sha256(templateFile), sharedPrefixTokens: shared)
        #else
            return nil
        #endif
    }
}

do {
    try await Reference.run(CommandLine.arguments)
} catch {
    FileHandle.standardError.write(Data("Error: \(error)\n".utf8))
    exit(1)
}
