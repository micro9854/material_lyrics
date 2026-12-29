import Foundation

/// Hears when the singer is holding a note, the same way as windows/src/Voice.cs:
/// follows the strongest harmonics in the middle of the stereo mix for as long as they stay put.
final class Voice {
    /// Seconds the current note has lasted, 0 while it is changing.
    var held: Double { sungNote && usualHeld < 0.5 ? note : 0 }
    private var note = 0.0, sungNote = false // the voice came in with this note, so it is not just the backing
    private var usualHeld = 0.0 // share of the last 15 s or so with a held note: near always means a synth, not a singer

    private(set) var singing = false // tones in the middle that rise above the backing
    private(set) var sung = 0.0 // seconds of singing so far, only ever grows
    private(set) var onsets = 0 // how many times the voice has come in or stepped up
    private var past: [[Double]] = [], turn = 0, floor = 0.0, fast = 0.0, dip = 0.0, since = 0

    private let n = 2048, hop = 512, rate: Double, lo: Int, hi: Int
    private var mid: [Double], side: [Double], re: [Double], im: [Double], win: [Double], co: [Double], si: [Double]
    private var v: [Double], peak: [Double], model: [Double]
    private var at = 0, fresh = 0, miss = 0, usual = 0.0

    init(rate: Double) {
        self.rate = rate
        lo = Int(170 * 2048 / rate)
        hi = Int(3400 * 2048 / rate)
        let zero = [Double](repeating: 0, count: 2048)
        mid = zero; side = zero; re = zero; im = zero
        win = (0..<2048).map { 0.5 - 0.5 * cos(2 * Double.pi * Double($0) / 2048) }
        co = (0..<1024).map { cos(2 * Double.pi * Double($0) / 2048) }
        si = (0..<1024).map { -sin(2 * Double.pi * Double($0) / 2048) }
        let some = [Double](repeating: 0, count: hi + 12)
        v = some; peak = some; model = some
        past = Array(repeating: some, count: 5)
    }

    /// Returns true when `held` has been worked out again (about 94 times a second).
    func feed(_ l: Double, _ r: Double) -> Bool {
        mid[at] = (l + r) * 0.5
        side[at] = (l - r) * 0.5
        at = (at + 1) & (n - 1)
        fresh += 1
        if fresh < hop { return false }
        fresh = 0
        look()
        return true
    }

    private func look() {
        for i in 0..<n { let j = (at + i) & (n - 1); re[i] = mid[j] * win[i]; im[i] = side[j] * win[i] }
        fft()
        var sum = 0.0, tone = 0.0, power = 0.0
        for k in (lo - 4)..<(hi + 8) {
            // Two real signals in one transform: middle in the real part, sides in the imaginary part.
            let ar = re[k], ai = im[k], br = re[n - k], bi = -im[n - k]
            let m = sqrt((ar + br) * (ar + br) + (ai + bi) * (ai + bi)) / 2
            let s = sqrt((ar - br) * (ar - br) + (ai - bi) * (ai - bi)) / 2
            v[k] = max(0, m - 1.2 * s)
            power += v[k] * v[k]
        }
        for k in lo..<hi {
            var near = 0.0
            for j in -4...4 { near += v[k + j] }
            peak[k] = v[k] >= v[k - 1] && v[k] > v[k + 1] && v[k] > near / 9 * 1.7 ? v[k] : 0
            sum += v[k]
            tone += peak[k]
        }
        var kept = 0.0, all = 1e-12
        for k in lo..<hi {
            if model[k] > 0 {
                var best = 0.0
                for j in 0...(1 + k / 45) { best = max(best, v[max(1, k - j)], v[min(k + j, hi)]) } // room for vibrato
                all += model[k]
                kept += min(model[k], best)
            }
            model[k] = model[k] * 0.80 + peak[k] * 0.20
            if model[k] < 1e-9 { model[k] = 0 }
        }
        // Only tones that were already there 50 ms ago: a drum hit is noise and does not last.
        var clear = 0.0
        for k in lo..<hi where peak[k] > 0 {
            let b = min(peak[k], max(past[turn][k], past[turn][k - 1], past[turn][k + 1]))
            clear += b * b
        }
        past[turn] = v
        turn = (turn + 1) % past.count
        fast += (sqrt(clear) - fast) * 0.25
        if floor == 0 { floor = fast; dip = fast }
        // The backing: a slow running middle value, which catches up fast when it is far off.
        if fast > 1e-6 { floor *= exp((fast < floor ? -0.003 : 0.003) * (fast > floor * 8 || fast < floor / 8 ? 12 : 1)) }
        let was = singing
        singing = fast > floor * (singing ? 1.5 : 2.0)
        if singing { sung += Double(hop) / rate }
        dip = min(dip * 1.01, fast)
        since += 1
        if singing && since > 11 && (!was || fast > dip * 1.5) {
            onsets += 1
            since = 0
            dip = fast
        } else if since < 11 {
            dip = max(dip, fast * 0.8)
        }
        let level = sqrt(power)
        usual = usual == 0 ? level : usual + (level - usual) * (level > usual ? 0.02 : 0.003)
        if kept / all > 0.66 && tone / (sum + 1e-12) > 0.20 && level / (usual + 1e-12) > 0.28 {
            miss = 0
            note += Double(hop) / rate
            if singing && note < 0.5 { sungNote = true }
        } else {
            miss += 1
            if miss >= 3 { note = 0; sungNote = false }
        }
        usualHeld += ((note > 0.28 ? 1 : 0) - usualHeld) * 0.0007
    }

    private func fft() {
        var j = 0
        for i in 1..<n {
            var bit = n >> 1
            while j & bit != 0 { j ^= bit; bit >>= 1 }
            j ^= bit
            if i < j { re.swapAt(i, j); im.swapAt(i, j) }
        }
        var len = 2
        while len <= n {
            let half = len / 2, step = n / len
            for i in stride(from: 0, to: n, by: len) {
                for k in 0..<half {
                    let a = i + k, b = a + half, c = co[k * step], s = si[k * step]
                    let x = re[b] * c - im[b] * s, y = re[b] * s + im[b] * c
                    re[b] = re[a] - x; im[b] = im[a] - y
                    re[a] += x; im[a] += y
                }
            }
            len <<= 1
        }
    }
}