// Material Lyrics for macOS: a menu bar app that draws behind the desktop icons.
import AppKit
import WebKit

struct Track: Equatable {
    var title = "", artist = "", album = "", art = ""
    var duration = 0.0
}

/// Asks the Spotify app what is playing. macOS asks the user for permission the first time.
final class Spotify {
    private let script = NSAppleScript(source: """
    tell application id "com.spotify.client"
        set s to player state as string
        if s is "stopped" then return {s}
        set t to current track
        return {s, player position, name of t, artist of t, album of t, duration of t, artwork url of t}
    end tell
    """)
    private(set) var denied = false

    /// nil when Spotify is closed or stopped.
    func read() -> (track: Track, position: Double, playing: Bool)? {
        // Never launch Spotify just by asking.
        guard !NSRunningApplication.runningApplications(withBundleIdentifier: "com.spotify.client").isEmpty else { return nil }
        var error: NSDictionary?
        guard let r = script?.executeAndReturnError(&error), error == nil else {
            denied = (error?[NSAppleScript.errorNumber] as? Int) == -1743
            return nil
        }
        denied = false
        guard r.numberOfItems >= 7 else { return nil }
        func text(_ i: Int) -> String { r.atIndex(i)?.stringValue ?? "" }
        let t = Track(title: text(3), artist: text(4), album: text(5), art: text(7), duration: (r.atIndex(6)?.doubleValue ?? 0) / 1000)
        return (t, r.atIndex(2)?.doubleValue ?? 0, text(1) == "playing")
    }
}

/// Time-synced lyrics from lrclib.net. Only title, artist, album and length are sent.
enum Lyrics {
    private static let folder: URL = {
        let u = FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0].appendingPathComponent("MaterialLyrics")
        try? FileManager.default.createDirectory(at: u, withIntermediateDirectories: true)
        return u
    }()

    static func find(_ t: Track) async -> String {
        let key = Data("\(t.title)\n\(t.artist)".utf8).base64EncodedString().replacingOccurrences(of: "/", with: "_")
        let file = folder.appendingPathComponent(String(key.prefix(200)) + ".lrc")
        if let s = try? String(contentsOf: file, encoding: .utf8) { return s }
        for attempt in 0..<3 {
            do {
                let s = try await fetch(t)
                if !s.isEmpty { try? s.write(to: file, atomically: true, encoding: .utf8) }
                return s
            } catch { try? await Task.sleep(nanoseconds: UInt64(attempt + 1) * 2_000_000_000) }
        }
        return ""
    }

    private static func fetch(_ t: Track) async throws -> String {
        if let d = try await get("get", ["track_name": t.title, "artist_name": t.artist, "album_name": t.album, "duration": String(Int(t.duration.rounded()))]) as? [String: Any],
           let s = d["syncedLyrics"] as? String, !s.isEmpty { return s }
        var title = t.title.replacingOccurrences(of: #"\s*[\(\[](feat|ft|with)\b[^\)\]]*[\)\]]"#, with: "", options: [.regularExpression, .caseInsensitive])
        title = title.replacingOccurrences(of: #"\s+-\s+.*(remaster|version|edit|mix|live).*$"#, with: "", options: [.regularExpression, .caseInsensitive])
        let list = try await get("search", ["track_name": title, "artist_name": t.artist]) as? [[String: Any]] ?? []
        // A version with another length would drift, so take the closest and refuse far ones.
        let best = list.compactMap { d -> (String, Double)? in
            guard let s = d["syncedLyrics"] as? String, !s.isEmpty, let len = d["duration"] as? Double else { return nil }
            return (s, abs(len - t.duration))
        }.min { $0.1 < $1.1 }
        if let b = best, b.1 <= 6 { return b.0 }
        return ""
    }

    private static func get(_ path: String, _ query: [String: String]) async throws -> Any? {
        var c = URLComponents(string: "https://lrclib.net/api/" + path)!
        c.queryItems = query.map { URLQueryItem(name: $0.key, value: $0.value) }
        c.percentEncodedQuery = c.percentEncodedQuery?.replacingOccurrences(of: "+", with: "%2B")
        var q = URLRequest(url: c.url!, timeoutInterval: 15)
        q.setValue("MaterialLyrics/1.0", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await URLSession.shared.data(for: q)
        let code = (response as? HTTPURLResponse)?.statusCode ?? 0
        if code == 404 { return nil }
        guard code == 200 else { throw URLError(.badServerResponse) }
        return try JSONSerialization.jsonObject(with: data)
    }
}

/// One screen: a click-through window under the desktop icons.
final class Wall: NSObject, WKNavigationDelegate {
    let screen: NSScreen
    let window: NSWindow
    private let web: WKWebView
    private var ready = false
    private var waiting: [String] = []
    private var shown = false

    init(screen: NSScreen, index: Int) {
        self.screen = screen
        window = NSWindow(contentRect: screen.frame, styleMask: .borderless, backing: .buffered, defer: false)
        web = WKWebView(frame: NSRect(origin: .zero, size: screen.frame.size))
        super.init()
        window.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)
        window.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle, .fullScreenNone]
        window.ignoresMouseEvents = true
        window.isReleasedWhenClosed = false
        window.hasShadow = false
        window.backgroundColor = .black
        window.alphaValue = 0
        web.autoresizingMask = [.width, .height]
        web.navigationDelegate = self
        window.contentView = web
        window.setFrame(screen.frame, display: false)
        let page = Bundle.main.resourceURL!.appendingPathComponent("web/index.html")
        web.loadFileURL(page, allowingReadAccessTo: page.deletingLastPathComponent())
        run("LW.options({screen:\(index)})")
        NotificationCenter.default.addObserver(self, selector: #selector(occlusion), name: NSWindow.didChangeOcclusionStateNotification, object: window)
    }

    func run(_ js: String) { if ready { web.evaluateJavaScript(js) } else { waiting.append(js) } }

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        ready = true
        waiting.forEach { web.evaluateJavaScript($0) }
        waiting = []
    }

    // Stop drawing while other windows cover the desktop.
    @objc private func occlusion() { run("LW.options({active:\(window.occlusionState.contains(.visible))})") }

    /// Fades between the lyrics and the user's own wallpaper.
    func show(_ on: Bool) {
        guard on != shown else { return }
        shown = on
        if on { window.orderFront(nil) }
        NSAnimationContext.runAnimationGroup({ c in
            c.duration = 0.7
            window.animator().alphaValue = on ? 1 : 0
        }, completionHandler: { [weak self] in
            guard let self = self, !self.shown else { return }
            self.window.orderOut(nil)
        })
    }

    func close() { NotificationCenter.default.removeObserver(self); window.close() }
}

final class App: NSObject, NSApplicationDelegate {
    private let names = ["Orbit (calm)", "Bubbles (calm)", "Bounce (medium)", "Tiles (medium)", "Banners (wild)", "Tunnel (wild)", "Fly-through (medium)", "Poster (wild)"]
    private let spotify = Spotify()
    private let store = UserDefaults.standard
    private var walls: [Wall] = []
    private var item: NSStatusItem!
    private var track: Track?
    private var lyrics = "", cover = ""
    private var lastPlayed = Date.distantPast
    private var beat: AnyObject?

    private var style: Int { get { store.object(forKey: "style") as? Int ?? -1 } set { store.set(newValue, forKey: "style") } }
    private var offset: Double { get { store.double(forKey: "offset") } set { store.set(newValue, forKey: "offset") } }
    private var reacts: Bool { get { store.object(forKey: "reacts") as? Bool ?? true } set { store.set(newValue, forKey: "reacts") } }
    private var followSound: Bool { get { store.bool(forKey: "sound") } set { store.set(newValue, forKey: "sound") } }

    func applicationDidFinishLaunching(_ n: Notification) {
        item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        item.button?.image = NSImage(systemSymbolName: "music.note.list", accessibilityDescription: "Material Lyrics")
        buildMenu()
        buildWalls()
        NotificationCenter.default.addObserver(self, selector: #selector(buildWalls), name: NSApplication.didChangeScreenParametersNotification, object: nil)
        // Spotify announces play, pause and track changes straight away; the timer keeps the position exact.
        DistributedNotificationCenter.default().addObserver(self, selector: #selector(poll), name: NSNotification.Name("com.spotify.client.PlaybackStateChanged"), object: nil)
        let timer = Timer(timeInterval: 0.5, target: self, selector: #selector(poll), userInfo: nil, repeats: true)
        RunLoop.main.add(timer, forMode: .common)
        if followSound { startSound() }
    }

    private func all(_ js: String) { walls.forEach { $0.run(js) } }

    private func quoted(_ s: String) -> String {
        guard let d = try? JSONSerialization.data(withJSONObject: [s]), let j = String(data: d, encoding: .utf8) else { return "\"\"" }
        return String(j.dropFirst().dropLast())
    }

    @objc private func buildWalls() {
        walls.forEach { $0.close() }
        walls = NSScreen.screens.enumerated().map { Wall(screen: $1, index: $0) }
        sendOptions()
        sendSong()
        if !cover.isEmpty { all("LW.cover(\(quoted(cover)))") }
    }

    private func sendOptions() { all("LW.options({style:\(style),offset:\(offset),reacts:\(reacts)})") }
    private func sendSong() {
        guard let t = track else { return }
        all("LW.song(\(quoted(t.title)),\(quoted(t.artist)),\(t.duration),\(quoted(lyrics)))")
    }

    @objc private func poll() {
        let asked = Date()
        let r = spotify.read()
        let took = Date().timeIntervalSince(asked)
        if let r = r {
            if r.track != track { change(to: r.track) }
            all("LW.sync(\(r.position + (r.playing ? took / 2 : 0)),\(r.playing))")
            if r.playing { lastPlayed = Date() }
        }
        // The delay bridges the short gap between two songs.
        let on = Date().timeIntervalSince(lastPlayed) < 1.5
        walls.forEach { $0.show(on) }
        item.button?.toolTip = spotify.denied ? "Allow Material Lyrics to control Spotify in System Settings > Privacy & Security > Automation" : "Material Lyrics"
    }

    private func change(to t: Track) {
        track = t
        lyrics = ""
        cover = ""
        sendSong()
        Task { @MainActor in
            let s = await Lyrics.find(t)
            guard self.track == t else { return }
            self.lyrics = s
            self.sendSong()
        }
        Task { @MainActor in
            // The cover is only used for its colours.
            guard let u = URL(string: t.art), u.scheme == "https", let (d, _) = try? await URLSession.shared.data(from: u), self.track == t else { return }
            self.cover = "data:image/jpeg;base64," + d.base64EncodedString()
            self.all("LW.cover(\(self.quoted(self.cover)))")
        }
    }

    // ---------- menu ----------
    private func buildMenu() {
        let m = NSMenu()
        func add(_ title: String, _ action: Selector?, tag: Int = 0, on: Bool = false) {
            let i = NSMenuItem(title: title, action: action, keyEquivalent: "")
            i.target = self
            i.tag = tag
            i.state = on ? .on : .off
            m.addItem(i)
        }
        add("Auto (follows the song)", #selector(pickStyle), tag: -1, on: style == -1)
        for (i, n) in names.enumerated() { add(n, #selector(pickStyle), tag: i, on: style == i) }
        m.addItem(.separator())
        add("React to the words (includes flashes)", #selector(toggleReacts), on: reacts)
        m.addItem(.separator())
        add(String(format: "Lyric timing: %+.2f s", offset), nil)
        add("Lyrics earlier", #selector(shift), tag: 1)
        add("Lyrics later", #selector(shift), tag: -1)
        m.addItem(.separator())
        if #available(macOS 13.0, *) { add("Follow the beat (needs Screen Recording access)", #selector(toggleSound), on: followSound) }
        add("Quit", #selector(quit))
        item.menu = m
    }
    @objc private func pickStyle(_ i: NSMenuItem) { style = i.tag; sendOptions(); buildMenu() }
    @objc private func shift(_ i: NSMenuItem) { offset += 0.25 * Double(i.tag); sendOptions(); buildMenu() }
    @objc private func toggleReacts() { reacts.toggle(); sendOptions(); buildMenu() }
    @objc private func quit() { NSApp.terminate(nil) }
    @objc private func toggleSound() {
        followSound.toggle()
        if followSound { startSound() } else { stopSound() }
        buildMenu()
    }

    // ---------- beat ----------
    private func startSound() {
        guard #available(macOS 13.0, *) else { return }
        let b = BeatListener()
        b.onBeat = { [weak self] in self?.all("LW.beat()") }
        b.onVoice = { [weak self] held, sung, onsets, singing in self?.all("LW.voice(\(held),\(sung),\(onsets),\(singing))") }
        b.onLevel = { [weak self] level, hearing in self?.all("LW.level(\(level),\(hearing))") }
        b.onFail = { [weak self] message in
            guard let self = self else { return }
            self.followSound = false
            self.stopSound()
            self.buildMenu()
            let a = NSAlert()
            a.messageText = "Can't follow the beat"
            a.informativeText = "Allow Material Lyrics under System Settings > Privacy & Security > Screen Recording, reopen it and try again. Everything else keeps working without it.\n\n\(message)"
            a.runModal()
        }
        b.start()
        beat = b
    }
    private func stopSound() {
        if #available(macOS 13.0, *) { (beat as? BeatListener)?.stop() }
        beat = nil
        all("LW.level(0.5,false)")
    }
}

let app = NSApplication.shared
let delegate = App()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
