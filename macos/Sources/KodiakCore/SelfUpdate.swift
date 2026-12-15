import Foundation

/// Install Update closes Kodiak Cleaner, replaces it with the new version and opens it again, with nothing to drag (Windows 0.9.76,
/// Ted 2026-12-15: "close out the application automatically and update it silently"). A Mac app can't replace itself while it
/// runs, so a small shell script waits for this copy to quit, mounts the checked DMG read-only and out of sight, copies the new
/// Kodiak Cleaner.app over this one (staged beside it first, the old copy put back if the swap fails), unmounts and opens it.
/// Only when this copy sits in a folder it may write to and isn't running from a disk image or App Translocation; otherwise the
/// DMG opens as before.
public enum SelfUpdate {
    /// Whether the app at `bundlePath` can be replaced in place.
    public static func canReplace(bundlePath: String, folderWritable: Bool, bundleWritable: Bool) -> Bool {
        let path = (bundlePath as NSString).standardizingPath
        guard path.hasSuffix(".app"), folderWritable, bundleWritable else { return false }
        if path.hasPrefix("/Volumes/") || path.contains("/AppTranslocation/") { return false }
        return true
    }

    /// Run as `/bin/sh <script> <pid> <dmg> <target .app>`. Every path is a quoted argument, never pasted into the text.
    public static let script = """
    #!/bin/sh
    # Kodiak Cleaner update: waits for Kodiak Cleaner to quit, swaps in the new copy from the checked DMG and opens it.
    pid="$1"; dmg="$2"; target="$3"
    while kill -0 "$pid" 2>/dev/null; do sleep 0.2; done
    mnt=$(mktemp -d /tmp/kodiak-update.XXXXXX) || { open "$target"; exit 1; }
    if hdiutil attach -nobrowse -readonly -noautoopen -quiet -mountpoint "$mnt" "$dmg"; then
      app=$(find "$mnt" -maxdepth 1 -name '*.app' -type d | head -n 1)
      if [ -n "$app" ]; then
        staged="$target.kodiak-update"
        rm -rf "$staged" "$target.kodiak-old"
        if ditto "$app" "$staged"; then
          xattr -dr com.apple.quarantine "$staged" 2>/dev/null
          if mv "$target" "$target.kodiak-old"; then
            if mv "$staged" "$target"; then rm -rf "$target.kodiak-old"; else mv "$target.kodiak-old" "$target"; fi
          fi
        fi
        rm -rf "$staged"
      fi
      hdiutil detach -quiet "$mnt" || hdiutil detach -force -quiet "$mnt"
    fi
    rmdir "$mnt" 2>/dev/null
    open "$target"
    """
}
