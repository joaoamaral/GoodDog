import Cocoa
import CoreText
import AVFoundation

class AppDelegate: NSObject, NSApplicationDelegate {
    var statusItem: NSStatusItem!
    var timer: Timer?
    var overlayWindow: NSWindow?
    var overlayDismissWorkItem: DispatchWorkItem?
    var autoPaused = false      // paused by lock/sleep rather than by the user
    var isScreenLocked = false
    var isAsleep = false
    var faFont: NSFont?
    let synthesizer = AVSpeechSynthesizer()
    
    enum Phase {
        case sit, stand, move
        
        var label: String {
            switch self {
            case .sit: return "Sit"
            case .stand: return "Stand"
            case .move: return "Move"
            }
        }
        
        var actionPrompt: String {
            switch self {
            case .sit: return "Sit! (20m)"
            case .stand: return "Stand! (8m)"
            case .move: return "Move! (2m)"
            }
        }
        
        // Font Awesome 6 Free Solid Unicodes
        var faUnicode: String {
            switch self {
            case .sit: return "\u{f007}"   // fa-user
            case .stand: return "\u{f183}" // fa-person
            case .move: return "\u{f554}"  // fa-person-walking
            }
        }
        
        // Native macOS SF Symbols fallback if offline
        var sfSymbolName: String {
            switch self {
            case .sit: return "person.fill"
            case .stand: return "figure.stand"
            case .move: return "figure.walk"
            }
        }
        
        var duration: Int {
            switch self {
            case .sit: return 20 * 60
            case .stand: return 8 * 60
            case .move: return 2 * 60
            }
        }
        
        var next: Phase {
            switch self {
            case .sit: return .stand
            case .stand: return .move
            case .move: return .sit
            }
        }
    }
    
    var currentPhase: Phase = .sit
    var secondsRemaining: Int = Phase.sit.duration
    var isPaused = false
    
    func applicationDidFinishLaunching(_ notification: Notification) {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        loadFontAwesome()
        setupMenu()
        setupObservers()
        startTimer()
        showFlashOverlay(for: currentPhase)
    }
    
    func loadFontAwesome() {
        guard let url = URL(string: "https://use.fontawesome.com/releases/v6.5.1/webfonts/fa-solid-900.ttf") else { return }
        URLSession.shared.dataTask(with: url) { [weak self] data, _, _ in
            guard let data = data,
                  let descriptors = CTFontManagerCreateFontDescriptorsFromData(data as CFData) as? [CTFontDescriptor],
                  let descriptor = descriptors.first else { return }
            
            let ctFont = CTFontCreateWithFontDescriptor(descriptor, 14.0, nil)
            let postScriptName = CTFontCopyPostScriptName(ctFont) as String
            
            DispatchQueue.main.async {
                self?.faFont = NSFont(name: postScriptName, size: 14)
                self?.updateTitle()
            }
        }.resume()
    }
    
    func pawBrandImage(size: CGFloat) -> NSImage? {
        if let svgURL = Bundle.main.url(forResource: "logo", withExtension: "svg"),
           let img = NSImage(contentsOf: svgURL) {
            img.size = NSSize(width: size, height: size)
            img.isTemplate = true
            return img
        }
        let config = NSImage.SymbolConfiguration(pointSize: size, weight: .semibold)
        let img = NSImage(systemSymbolName: "pawprint.fill", accessibilityDescription: "Good Dog")?.withSymbolConfiguration(config)
        img?.isTemplate = true
        return img
    }
    
    func iconForPhase(_ phase: Phase, size: CGFloat) -> NSImage? {
        if let baseFont = faFont, let font = NSFont(name: baseFont.fontName, size: size) {
            let attrs: [NSAttributedString.Key: Any] = [
                .font: font,
                .foregroundColor: NSColor.labelColor
            ]
            let attrStr = NSAttributedString(string: phase.faUnicode, attributes: attrs)
            let strSize = attrStr.size()
            let imgSize = NSSize(width: ceil(strSize.width) + 2, height: ceil(strSize.height))
            
            let image = NSImage(size: imgSize, flipped: false) { _ in
                attrStr.draw(at: NSPoint(x: 1, y: 0))
                return true
            }
            image.isTemplate = true
            return image
        } else {
            let config = NSImage.SymbolConfiguration(pointSize: size, weight: .semibold)
            let img = NSImage(systemSymbolName: phase.sfSymbolName, accessibilityDescription: phase.label)?.withSymbolConfiguration(config)
            img?.isTemplate = true
            return img
        }
    }
    
    func compositeMenuBarIcon(for phase: Phase) -> NSImage? {
        let paw = pawBrandImage(size: 13)
        let phaseIcon = iconForPhase(phase, size: 13)
        guard let p1 = paw, let p2 = phaseIcon else { return phaseIcon ?? paw }
        
        let spacing: CGFloat = 4
        let totalWidth = p1.size.width + spacing + p2.size.width
        let maxHeight = max(p1.size.height, p2.size.height)
        
        let combined = NSImage(size: NSSize(width: totalWidth, height: maxHeight), flipped: false) { _ in
            p1.draw(in: NSRect(x: 0, y: (maxHeight - p1.size.height) / 2, width: p1.size.width, height: p1.size.height))
            p2.draw(in: NSRect(x: p1.size.width + spacing, y: (maxHeight - p2.size.height) / 2, width: p2.size.width, height: p2.size.height))
            return true
        }
        combined.isTemplate = true
        return combined
    }
    
    func setupObservers() {
        let wsCenter = NSWorkspace.shared.notificationCenter
        wsCenter.addObserver(self, selector: #selector(handleSystemSleep), name: NSWorkspace.willSleepNotification, object: nil)
        wsCenter.addObserver(self, selector: #selector(handleSystemWake), name: NSWorkspace.didWakeNotification, object: nil)
        
        let distCenter = DistributedNotificationCenter.default()
        distCenter.addObserver(self, selector: #selector(handleScreenLock), name: NSNotification.Name("com.apple.screenIsLocked"), object: nil)
        distCenter.addObserver(self, selector: #selector(handleScreenUnlock), name: NSNotification.Name("com.apple.screenIsUnlocked"), object: nil)
    }
    
    // Auto-pause while the screen is locked or the Mac is asleep, and resume only
    // once it is both unlocked and awake (unless the user paused it themselves).
    @objc func handleSystemSleep() { isAsleep = true; autoPause() }
    @objc func handleSystemWake() { isAsleep = false; autoResume() }
    @objc func handleScreenLock() { isScreenLocked = true; autoPause() }
    @objc func handleScreenUnlock() { isScreenLocked = false; autoResume() }
    
    func autoPause() {
        if !isPaused {
            isPaused = true
            autoPaused = true
        }
        updateTitle()
    }
    
    func autoResume() {
        if autoPaused && !isScreenLocked && !isAsleep {
            isPaused = false
            autoPaused = false
        }
        updateTitle()
    }
    
    func setupMenu() {
        let menu = NSMenu()
        let headerItem = NSMenuItem(title: "Good Dog — 20-8-2 Trainer", action: nil, keyEquivalent: "")
        headerItem.isEnabled = false
        menu.addItem(headerItem)
        menu.addItem(NSMenuItem.separator())
        menu.addItem(NSMenuItem(title: "Skip to Next Phase", action: #selector(skipPhase), keyEquivalent: "s"))
        menu.addItem(NSMenuItem(title: "Pause / Resume", action: #selector(togglePause), keyEquivalent: "p"))
        menu.addItem(NSMenuItem(title: "Reset Cycle", action: #selector(resetCycle), keyEquivalent: "r"))
        menu.addItem(NSMenuItem.separator())
        menu.addItem(NSMenuItem(title: "Quit Good Dog", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))
        statusItem.menu = menu
    }
    
    func startTimer() {
        updateTitle()
        timer = Timer.scheduledTimer(withTimeInterval: 1.0, repeats: true) { [weak self] _ in
            guard let self = self, !self.isPaused else { return }
            if self.secondsRemaining > 0 {
                self.secondsRemaining -= 1
                self.updateTitle()
            } else {
                self.advancePhase()
            }
        }
    }
    
    func updateTitle() {
        let mins = secondsRemaining / 60
        let secs = secondsRemaining % 60
        let prefix = isPaused ? "⏸ " : ""
        
        statusItem.button?.image = compositeMenuBarIcon(for: currentPhase)
        statusItem.button?.imagePosition = .imageLeading
        statusItem.button?.title = String(format: " %@%@ %02d:%02d", prefix, currentPhase.label, mins, secs)
    }
    
    func advancePhase() {
        currentPhase = currentPhase.next
        secondsRemaining = currentPhase.duration
        updateTitle()
        showFlashOverlay(for: currentPhase)
    }
    
    func showFlashOverlay(for phase: Phase) {
        overlayDismissWorkItem?.cancel()
        overlayWindow?.orderOut(nil)
        speakPhase(phase)
        
        guard let screen = NSScreen.main else { return }
        let width: CGFloat = 440
        let height: CGFloat = 110
        let x = screen.frame.midX - (width / 2)
        let y = screen.visibleFrame.maxY - height - 24
        
        let window = NSWindow(
            contentRect: NSRect(x: x, y: y, width: width, height: height),
            styleMask: [.borderless],
            backing: .buffered,
            defer: false
        )
        window.isReleasedWhenClosed = false
        window.level = .screenSaver
        window.isOpaque = false
        window.backgroundColor = .clear
        window.ignoresMouseEvents = true
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        
        let visualEffect = NSVisualEffectView(frame: NSRect(x: 0, y: 0, width: width, height: height))
        visualEffect.material = .hudWindow
        visualEffect.state = .active
        visualEffect.wantsLayer = true
        visualEffect.layer?.cornerRadius = 20
        visualEffect.layer?.borderWidth = 1.5
        visualEffect.layer?.borderColor = NSColor.white.withAlphaComponent(0.25).cgColor
        
        let iconView = NSImageView(frame: NSRect(x: 28, y: 27, width: 56, height: 56))
        iconView.image = iconForPhase(phase, size: 42)
        iconView.contentTintColor = .white
        
        let titleLabel = NSTextField(labelWithString: phase.actionPrompt)
        titleLabel.frame = NSRect(x: 100, y: 52, width: 320, height: 34)
        titleLabel.font = NSFont.systemFont(ofSize: 26, weight: .bold)
        titleLabel.textColor = .white
        
        let subLabel = NSTextField(labelWithString: "Good Dog • 20-8-2 Posture Trainer")
        subLabel.frame = NSRect(x: 100, y: 26, width: 320, height: 22)
        subLabel.font = NSFont.systemFont(ofSize: 15, weight: .medium)
        subLabel.textColor = NSColor.white.withAlphaComponent(0.75)
        
        visualEffect.addSubview(iconView)
        visualEffect.addSubview(titleLabel)
        visualEffect.addSubview(subLabel)
        window.contentView = visualEffect
        
        window.alphaValue = 0
        window.orderFrontRegardless()
        self.overlayWindow = window
        
        NSAnimationContext.runAnimationGroup({ context in
            context.duration = 0.25
            window.animator().alphaValue = 1.0
        })
        
        let dismissItem = DispatchWorkItem { [weak self, weak window] in
            guard let window = window else { return }
            NSAnimationContext.runAnimationGroup({ context in
                context.duration = 0.5
                window.animator().alphaValue = 0.0
            }) {
                window.orderOut(nil)
                if self?.overlayWindow === window {
                    self?.overlayWindow = nil
                }
            }
        }
        overlayDismissWorkItem = dismissItem
        DispatchQueue.main.asyncAfter(deadline: .now() + 3.5, execute: dismissItem)
    }
    
    func speakPhase(_ phase: Phase) {
        NSSound(named: "Tink")?.play()
        if synthesizer.isSpeaking {
            synthesizer.stopSpeaking(at: .immediate)
        }
        let utterance = AVSpeechUtterance(string: phase.label)
        synthesizer.speak(utterance)
    }
    
    @objc func skipPhase() { advancePhase() }
    @objc func togglePause() { isPaused.toggle(); autoPaused = false; updateTitle() }
    @objc func resetCycle() {
        currentPhase = .sit
        secondsRemaining = currentPhase.duration
        isPaused = false
        autoPaused = false
        updateTitle()
        showFlashOverlay(for: currentPhase)
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
