import AVFoundation
import ScreenCaptureKit

/// Finds beats and energy in the sound the Mac is playing (not the microphone).
/// Samples are analysed in memory and thrown away. No picture of the screen is used.
@available(macOS 13.0, *)
final class BeatListener: NSObject, SCStreamOutput, SCStreamDelegate {
    var onBeat: () -> Void = {}
    var onLevel: (Double, Bool) -> Void = { _, _ in }
    var onVoice: (Double, Double, Int, Bool) -> Void = { _, _, _, _ in }
    var onFail: (String) -> Void = { _ in }

    private var stream: SCStream?
    private var stopped = false
    private let queue = DispatchQueue(label: "beat")
    private let rate = 48000.0

    func start() {
        Task {
            do {
                let content = try await SCShareableContent.excludingDesktopWindows(false, onScreenWindowsOnly: true)
                guard let display = content.displays.first else { throw NSError(domain: "MaterialLyrics", code: 1) }
                let c = SCStreamConfiguration()
                c.capturesAudio = true
                c.sampleRate = Int(rate)
                c.channelCount = 2
                c.width = 2 // the API insists on a picture, so ask for the smallest and ignore it
                c.height = 2
                c.minimumFrameInterval = CMTime(value: 1, timescale: 1)
                let s = SCStream(filter: SCContentFilter(display: display, excludingWindows: []), configuration: c, delegate: self)
                try s.addStreamOutput(self, type: .audio, sampleHandlerQueue: queue)
                try await s.startCapture()
                await MainActor.run { if self.stopped { s.stopCapture { _ in } } else { self.stream = s } }
            } catch {
                await MainActor.run { if !self.stopped { self.onFail(error.localizedDescription) } }
            }
        }
    }

    func stop() {
        stopped = true
        stream?.stopCapture { _ in }
        stream = nil
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        DispatchQueue.main.async { if !self.stopped { self.onFail(error.localizedDescription) } }
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer buffer: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .audio else { return }
        try? buffer.withAudioBufferList { list, _ in
            guard let b = list.first, let p = b.mData?.assumingMemoryBound(to: Float.self) else { return }
            let step = max(1, Int(b.mNumberChannels)), count = Int(b.mDataByteSize) / MemoryLayout<Float>.size / step
            // Left and right come either in two buffers or taking turns in one.
            let other = list.count > 1 ? list[1].mData?.assumingMemoryBound(to: Float.self) : step > 1 ? p + 1 : nil
            for i in 0..<count {
                let l = Double(p[i * step]), r = other.map { Double($0[i * step]) } ?? l
                if voice.feed(l, r) { tellVoice() }
                feed((l + r) * 0.5)
            }
        }
    }

    // ---------- analysis, the same as windows/src/Beat.cs ----------
    private var l1 = 0.0, l2 = 0.0, eb = 0.0, ea = 0.0, n = 0, hops = 0
    private var meanB = 0.0, varB = 0.0, prevB = 0.0, loud = 0.0, usual = 0.0, rateB = 1.8
    private var intensity = 0.55, normal = 0.62, spread = 0.006, lastBeat = -9.0, quiet = 0
    private lazy var voice = Voice(rate: rate)
    private var looks = 0
    private lazy var k = 1 - exp(-2 * Double.pi * 140 / rate)

    private func feed(_ s: Double) {
        l1 += k * (s - l1)
        l2 += k * (l1 - l2)
        eb += l2 * l2
        ea += s * s
        n += 1
        let hop = Int(rate) / 100
        guard n >= hop else { return }

        // Every 10 ms: a beat is a sudden rise of bass above its recent average.
        let b = sqrt(eb / Double(hop)), a = sqrt(ea / Double(hop))
        n = 0; eb = 0; ea = 0; hops += 1
        let now = Double(hops) / 100
        if a < 1e-5 {
            prevB = b
            quiet += 1
            if quiet == 100 { report(false) }
            return
        }
        quiet = 0
        let dev = sqrt(varB)
        let hit = b > meanB * 1.18 + dev * 0.7 && b > prevB * 1.04 && now - lastBeat > 0.26
        meanB += (b - meanB) * 0.012
        varB += ((b - meanB) * (b - meanB) - varB) * 0.012
        prevB = prevB * 0.6 + b * 0.4
        if hit {
            lastBeat = now
            rateB += 0.25
            DispatchQueue.main.async { self.onBeat() }
        }
        rateB -= rateB * 0.0025
        if usual == 0 { loud = a; usual = a }
        loud += (a - loud) * 0.006
        usual += (a - usual) * 0.0005
        let lift = max(0, min(1, 0.5 + 1.6 * (loud / usual - 1)))
        let punch = min(1, dev / (meanB + 1e-6) / 0.8)
        let x = 0.5 * lift + 0.3 * min(1, rateB / 2.6) + 0.2 * punch
        intensity += (x - intensity) * 0.008
        normal += (intensity - normal) * 0.0005
        spread += ((intensity - normal) * (intensity - normal) - spread) * 0.0005
        if hops % 20 == 0 { report(true) }
    }

    private func tellVoice() {
        looks += 1
        guard looks % 3 == 0, quiet < 100 else { return } // about 30 times a second
        let v = (voice.held, voice.sung, voice.onsets, voice.singing)
        DispatchQueue.main.async { if !self.stopped { self.onVoice(v.0, v.1, v.2, v.3) } }
    }

    private func report(_ hearing: Bool) {
        let level = 0.5 + 0.22 * (intensity - normal) / sqrt(spread + 0.001) + 0.25 * (intensity - 0.62)
        DispatchQueue.main.async { if !self.stopped { self.onLevel(level, hearing) } }
    }
}
