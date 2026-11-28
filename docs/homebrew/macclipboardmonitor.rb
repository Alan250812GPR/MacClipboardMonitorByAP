# Homebrew Cask template (unsigned).
# Usage with a personal tap, e.g.:
#   brew tap YOURUSER/macclipboardmonitor
#   brew install --cask macclipboardmonitor
#
# After creating a GitHub Release for tag v1.1.0, replace url/sha256.

cask "macclipboardmonitor" do
  version "1.1.0"
  sha256 :no_check # replace with sha256 of the Release .dmg when publishing

  url "https://github.com/YOURUSER/MacClipboardMonitorByAP/releases/download/v#{version}/MacClipboardMonitor_v#{version}_arm64.dmg"
  name "MacClipboardMonitor"
  desc "Clipboard history manager for macOS (Win+V style)"
  homepage "https://github.com/YOURUSER/MacClipboardMonitorByAP"

  depends_on macos: ">= :ventura"

  app "MacClipboardMonitor.app"

  caveats <<~EOS
    This cask installs an unsigned build. On first launch, right-click the app
    and choose Open, or run: xattr -cr #{appdir}/MacClipboardMonitor.app
    See docs/gatekeeper.md in the repository.
  EOS

  zap trash: [
    "~/Library/Application Support/MacClipboardMonitor",
  ]
end
