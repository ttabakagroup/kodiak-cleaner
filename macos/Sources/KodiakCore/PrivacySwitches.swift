import Foundation

/// Privacy Switches (Ted, 2026-12-06; the Windows edition's PrivacySwitches.cs and the Linux edition's privacy_switches.py):
/// macOS privacy choices that are spread over several Settings panels, in one list A to Z. Every switch only sets your own
/// account's preferences with `defaults` (no administrator password); turning one off deletes the value, which puts macOS's
/// default back. Some take effect after the Dock or Finder restarts, which the page does for you.
public enum PrivacySwitches {
    public struct Value: Equatable, Sendable {
        public var domain: String
        public var key: String
        /// The `defaults write` type flag: "-bool" or "-int".
        public var type: String
        /// What `defaults write` sets for the private choice ("false", "0", "2").
        public var privateValue: String

        /// What `defaults read` prints when the private choice is set (booleans read back as 0 or 1).
        public var readBack: String {
            guard type == "-bool" else { return privateValue }
            return ["true", "yes", "1"].contains(privateValue.lowercased()) ? "1" : "0"
        }
    }

    public struct Switch: Equatable, Sendable, Identifiable {
        public var title: String
        public var what: String
        public var values: [Value]
        /// The program to restart so the change shows ("Dock", "Finder"), or "".
        public var restart: String = ""

        /// The command-line id: the title in lower case, words joined by "-".
        public var id: String {
            title.lowercased().replacingOccurrences(of: "'", with: "").split(separator: " ").joined(separator: "-")
        }
    }

    static let global = "NSGlobalDomain"

    /// A to Z by title.
    public static let all: [Switch] = [
        Switch(title: "Don't Remember Recent Documents", what: "Apps stop keeping an Open Recent list of the files you opened.",
               values: [Value(domain: global, key: "NSRecentDocumentsLimit", type: "-int", privateValue: "0")]),
        Switch(title: "Don't Show Recent Apps in the Dock", what: "The Dock stops keeping apps you opened recently beside your own.",
               values: [Value(domain: "com.apple.dock", key: "show-recents", type: "-bool", privateValue: "false")], restart: "Dock"),
        Switch(title: "Don't Show Recent Tags in Finder", what: "Finder's sidebar stops listing the tags you used lately.",
               values: [Value(domain: "com.apple.finder", key: "ShowRecentTags", type: "-bool", privateValue: "false")], restart: "Finder"),
        Switch(title: "Never Share Siri Recordings", what: "Recordings of what you say to Siri and Dictation aren't shared with Apple to improve them.",
               values: [Value(domain: "com.apple.assistant.support", key: "Siri Data Sharing Opt-In Status", type: "-int", privateValue: "2")]),
        Switch(title: "Save New Documents on This Mac", what: "Save puts new documents on this Mac first, not in iCloud Drive.",
               values: [Value(domain: global, key: "NSDocumentSaveNewDocumentsToCloud", type: "-bool", privateValue: "false")]),
        Switch(title: "Turn Off Look Up Suggestions", what: "Look Up (Force Click or Control-Command-D) only searches this Mac's dictionaries, not online suggestions.",
               values: [Value(domain: "com.apple.lookup.shared", key: "LookupSuggestionsDisabled", type: "-bool", privateValue: "true")]),
        Switch(title: "Turn Off Personalized Ads", what: "Apple's ads in the App Store, Apple News and Stocks stop using what Apple knows about you.",
               values: [Value(domain: "com.apple.AdLib", key: "allowApplePersonalizedAdvertising", type: "-bool", privateValue: "false")]),
    ]

    /// Runs `defaults` (or a stand-in for tests): arguments in, (worked, output) out.
    public typealias Runner = @Sendable ([String]) -> (Bool, String)

    public static let defaultsRunner: Runner = { args in
        let r = Run.program("/usr/bin/defaults", args, timeout: 15)
        return (r.code == 0, r.output.trimmingCharacters(in: .whitespacesAndNewlines))
    }

    public static func isOn(_ s: Switch, run: Runner = defaultsRunner) -> Bool {
        s.values.allSatisfy { v in
            let (ok, out) = run(["read", v.domain, v.key])
            return ok && out == v.readBack
        }
    }

    /// On: the private choice. Off: macOS's default (the value is deleted). Returns a problem or "".
    public static func set(_ s: Switch, on: Bool, run: Runner = defaultsRunner) -> String {
        for v in s.values {
            if on {
                let (ok, _) = run(["write", v.domain, v.key, v.type, v.privateValue])
                if !ok { return "\(s.title) couldn't be changed." }
            } else {
                // Deleting a value that isn't there fails, and that's fine: the default is already in use.
                _ = run(["delete", v.domain, v.key])
            }
        }
        return ""
    }

    /// The programs to restart after changing these switches, A to Z, each once.
    public static func restarts(_ changed: [Switch]) -> [String] {
        Array(Set(changed.map(\.restart).filter { !$0.isEmpty })).sorted()
    }

    public static func restart(_ program: String) {
        guard ["Dock", "Finder"].contains(program) else { return }
        Run.program("/usr/bin/killall", [program], timeout: 10)
    }
}
