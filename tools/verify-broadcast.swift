// macOS, from the project root:
// swift -module-cache-path .tools/swift-cache tools/verify-broadcast.swift [movie.mp4] [--strict]
// Both the original 16 s and current 32 s captures start with 4 s of chase view.
import AVFoundation
import Foundation

struct VerificationError: LocalizedError {
    let errorDescription: String?
    init(_ reason: String) { errorDescription = reason }
}

func db(_ power: Double) -> Double { 10 * log10(max(1e-12, power)) }
func format(_ x: Double) -> String { String(format: "%.2f", x) }

// Sum powers using decoded samples, so two identical channels register as mono.
struct Meter {
    var left = 0.0, right = 0.0, cross = 0.0, peak = 0.0
    var count = 0
    mutating func add(_ l: Double, _ r: Double) {
        left += l*l
        right += r*r
        cross += l*r
        peak = max(peak, abs(l), abs(r))
        count += 1
    }
    mutating func merge(_ m: Meter) {
        left += m.left
        right += m.right
        cross += m.cross
        peak = max(peak, m.peak)
        count += m.count
    }
    var rms: Double { db((left + right) / (2 * Double(max(1, count)))) }
    var balance: Double { db(right / Double(max(1, count))) - db(left / Double(max(1, count))) }
    var correlation: Double { cross / max(1e-12, sqrt(left * right)) }
    var width: Double { db((left + right - 2*cross) / max(1e-12, left + right + 2*cross)) }
}

struct Scene {
    let mix: Meter
    let swing: Double

    init(_ title: String, _ windows: ArraySlice<Meter>) throws {
        let total = windows.reduce(into: Meter()) { $0.merge($1) }
        guard total.rms > -55 else { throw VerificationError("\(title) is nearly silent.") }
        mix = total
        // Exclude silent gaps and tails more than 18 dB below the scene RMS.
        // The indices are movie timestamps in tenths of a second.
        let floor = max(-55, total.rms - 18)
        let active = windows.indices.filter { windows[$0].rms > floor }
        guard active.count >= 10 else { throw VerificationError("Too little audible \(title) audio.") }
        let balance = active.map { windows[$0].balance }.sorted()
        let levels = active.map { windows[$0].rms }.sorted()
        let trim = active.count / 10
        let spread = levels[levels.count - 1 - trim] - levels[trim]
        print("\(title)  RMS \(format(total.rms)) dBFS  peak \(format(db(total.peak*total.peak))) dBFS  side/mid \(format(total.width)) dB  correlation \(String(format: "%.4f", total.correlation))")
        print("  100 ms right/left range \(format(balance.first!)) to \(format(balance.last!)) dB  RMS P90−P10 \(format(spread)) dB")
        // Look for opposite sides of a pass within two seconds. Reject silent
        // gaps and a one-step change like a hard cut. This measures the mix,
        // not an isolated engine or a Doppler shift.
        var best = 0.0, start = active[0], end = active[0]
        for i in active {
            for j in active where j - i >= 3 && j - i <= 20 {
                let a = windows[i].balance, b = windows[j].balance
                let span = abs(b-a)
                guard min(a,b) <= -1, max(a,b) >= 1, span > best,
                      (i..<j).allSatisfy({ windows[$0].rms > floor &&
                          abs(windows[$0+1].balance - windows[$0].balance) < 0.75 * span }) else { continue }
                best = span
                start = i
                end = j
            }
        }
        swing = best
        if best > 0 {
            let a = windows[start].balance, b = windows[end].balance
            let peak = (start...end).max { windows[$0].rms < windows[$1].rms }!
            print("  Pan \(format(a)) dB at \(format((Double(start)+0.5)/10)) s to \(format(b)) dB at \(format((Double(end)+0.5)/10)) s  swing \(format(best)) dB")
            print("  RMS during sweep \(format(windows[start].rms)) → \(format(windows[peak].rms)) at \(format((Double(peak)+0.5)/10)) s → \(format(windows[end].rms)) dBFS")
        } else {
            print("  No pan across centre reaching 1 dB on each side within 2 s.")
        }
    }
}

func verify(_ path: String, strict: Bool) async throws {
    let movie = AVURLAsset(url: URL(fileURLWithPath: path))
    let tracks = try await movie.loadTracks(withMediaType: .audio)
    let video = try await movie.loadTracks(withMediaType: .video)
    guard tracks.count == 1, video.count == 1, let track = tracks.first,
          let description = try await track.load(.formatDescriptions).first,
          let asbd = CMAudioFormatDescriptionGetStreamBasicDescription(description)?.pointee,
          asbd.mFormatID == kAudioFormatMPEG4AAC, asbd.mChannelsPerFrame == 2,
          asbd.mSampleRate == 48_000 else {
        throw VerificationError("Expected one video track and one 48 kHz stereo AAC track.")
    }
    // Measure against the picture so a short or truncated soundtrack cannot
    // silently reduce the length of the scene under test.
    let picture = try await video[0].load(.timeRange).duration.seconds
    guard let seconds = [16, 32].first(where: { abs(picture - Double($0)) < 0.04 }) else {
        throw VerificationError("Expected a 16 s or 32 s broadcast, got \(format(picture)) s.")
    }
    let kbps = Double(try await track.load(.estimatedDataRate)) / 1000
    let duration = try await track.load(.timeRange).duration.seconds
    print("\(path)  AAC 48 kHz stereo  \(format(kbps)) kb/s estimated  \(format(duration)) s")

    let reader = try AVAssetReader(asset: movie)
    let output = AVAssetReaderTrackOutput(track: track, outputSettings: [
        AVFormatIDKey: kAudioFormatLinearPCM,
        AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true,
        AVLinearPCMIsBigEndianKey: false, AVLinearPCMIsNonInterleaved: false
    ])
    guard reader.canAdd(output) else { throw VerificationError("Cannot decode AAC to stereo PCM.") }
    reader.add(output)
    guard reader.startReading() else { throw reader.error ?? VerificationError("Cannot read movie.") }
    let rate = Int(asbd.mSampleRate), frameCount = rate * seconds
    var windows = [Meter](repeating: Meter(), count: seconds * 10)
    var next = 0
    while let sample = output.copyNextSampleBuffer() {
        let first = Int((sample.presentationTimeStamp.seconds * Double(rate)).rounded())
        guard first <= next + 1, let block = CMSampleBufferGetDataBuffer(sample) else {
            throw VerificationError("Missing PCM at \(format(Double(next)/Double(rate))) s.")
        }
        let count = CMSampleBufferGetNumSamples(sample)
        var pcm = [Float](repeating: 0, count: count * 2)
        let status = pcm.withUnsafeMutableBytes { bytes in
            CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: bytes.count, destination: bytes.baseAddress!)
        }
        guard status == noErr else { throw VerificationError("Cannot read PCM samples.") }
        for i in 0..<count where first + i >= next && first + i < frameCount {
            let left = pcm[i*2], right = pcm[i*2+1]
            guard left.isFinite, right.isFinite else { throw VerificationError("Non-finite audio.") }
            windows[(first+i)/(rate/10)].add(Double(left), Double(right))
        }
        next = max(next, first + count)
        if next >= frameCount { break }
    }
    guard reader.status != .failed else { throw reader.error ?? VerificationError("Audio decode failed.") }
    // Allow one AAC packet of trailing encoder padding.
    guard windows.reduce(0, { $0 + $1.count }) >= frameCount - 1024 else {
        throw VerificationError("Incomplete audio for the \(seconds) s broadcast.")
    }
    let chase = try Scene("Chase 0–4 s", windows[0..<40])
    let tv = try Scene("TV 4–\(seconds) s", windows[40...])
    // Movie Maker can keep writing valid AAC packets after a premature mute.
    for second in 4..<seconds {
        let block = windows[(second*10)..<((second+1)*10)]
        if block.reduce(into: Meter(), { $0.merge($1) }).rms <= -55 {
            throw VerificationError("TV audio is nearly silent at \(second) s.")
        }
    }
    var issues = [String]()
    if kbps < 160 { issues.append("AAC average below 160 kb/s") }
    if tv.mix.width < -30 { issues.append("TV side signal below −30 dB relative to mid") }
    if tv.mix.width < chase.mix.width + 3 { issues.append("TV stereo width increase below 3 dB") }
    if tv.swing < max(4, chase.swing + 1) { issues.append("weak TV pan across centre") }
    if !issues.isEmpty {
        let summary = issues.joined(separator: ", ")
        if strict { throw VerificationError(summary) }
        print("Review needed — \(summary)")
    } else {
        print("PASS  TV audio widens and crosses centre more strongly than chase.")
    }
}

let args = CommandLine.arguments.dropFirst()
let paths = args.filter { $0 != "--strict" }
guard paths.count <= 1, !paths.contains(where: { $0.hasPrefix("-") }) else {
    print("Usage: swift -module-cache-path .tools/swift-cache tools/verify-broadcast.swift [movie.mp4] [--strict]")
    exit(64)
}
do {
    try await verify(paths.first ?? "Builds/TrackLab-Broadcast.mp4", strict: args.contains("--strict"))
} catch {
    let detail = error is VerificationError ? error.localizedDescription : String(describing: error)
    FileHandle.standardError.write(Data("Broadcast verification failed: \(detail)\n".utf8))
    exit(1)
}
