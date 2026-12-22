// Encode Godot Movie Maker's PNG sequence and audio as H.264/AAC and a silent README loop.
import AVFoundation
import CoreGraphics
import Foundation
import ImageIO

struct CaptureError: LocalizedError {
    let errorDescription: String?
    init(_ reason: String) { errorDescription = reason }
}

enum Recording: String {
    case intro, broadcast, incident
    // GIF frame delays have centisecond precision.
    static let studioTicks = 240
    var excerpt: (start: Int, duration: Int, width: Int) {
        switch self {
        case .intro: return (Self.studioTicks + 25, 180, 640)
        case .broadcast: return (410, 290, 720)
        case .incident: return (570, 305, 640)
        }
    }
}

@main struct MovieEncoder {
    static let width = 1280, height = 800

    static func main() async {
        do {
            let args = CommandLine.arguments
            guard args.count == 5, let mode = Recording(rawValue: args[2]),
                  let count = Int(args[3]), count > 0, let fps = Int32(args[4]), fps > 0 else {
                throw CaptureError("Usage: encode <frames-directory> <intro|broadcast|incident> <frame-count> <fps>")
            }
            let directory = URL(fileURLWithPath: args[1], isDirectory: true)
            let images = try FileManager.default.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil)
                .filter { $0.pathExtension.lowercased() == "png" && $0.lastPathComponent.hasPrefix("frame") }
                .sorted { $0.lastPathComponent.localizedStandardCompare($1.lastPathComponent) == .orderedAscending }
            guard images.count >= count else {
                throw CaptureError("Only \(images.count) of \(count) Godot frames were recorded.")
            }
            // An occluded macOS window can keep writing the last rendered frame.
            // Reject a frozen camera before replacing either the movie or its GIF.
            let stride = max(1, Int(fps)/4)
            let lead = mode == .intro ? Recording.studioTicks * Int(fps) / 100 : 0
            func identical(_ a: Int, _ b: Int) -> Bool {
                FileManager.default.contentsEqual(atPath: images[a].path, andPath: images[b].path)
            }
            // The studio mark may hold between fades. Require motion across
            // the ident as a whole, then check every moving shot as before.
            if lead > 0 {
                guard lead < count, (0..<lead).contains(where: { !identical(0, $0) }) else {
                    throw CaptureError("The studio ident is missing or frozen.")
                }
            }
            for i in Swift.stride(from: lead + stride, to: count, by: stride) {
                if identical(i-stride, i) {
                    throw CaptureError("Repeated frames at \(i). Keep the recording window visible and retry.")
                }
            }
            let sound = directory.appendingPathComponent("frame.wav")
            let duration = Double(count)/Double(fps)
            // Intro.wav alone would start the score 72 frames too soon.
            // Verify that both cues reached the captured Godot mix.
            if mode == .intro {
                let cut = Double(Recording.studioTicks)/100
                // Studio.wav rings through 2.95 s. The crowd runs from score
                // time 4.60 to 21.60, then decays before the menu enters at
                // 24.975. Check both ends of the score outside these overlaps.
                guard duration >= cut + 26.6,
                      audible(sound, during: 0.1..<(cut - 0.1)),
                      audible(sound, during: (cut + 1.0)..<(cut + 3.4)),
                      audible(sound, during: (cut + 23.2)..<(cut + 24.5)) else {
                    throw CaptureError("The recorded studio ident or intro audio is missing or silent.")
                }
            } else if !audible(sound, during: 0..<duration) {
                throw CaptureError("Godot \(mode.rawValue) audio is missing or silent.")
            }
            print("Encoding \(count) frames with \(sound.lastPathComponent)")
            let output = directory.appendingPathComponent("movie.mp4")
            let frames = Array(images.prefix(count))
            try await encode(frames, sound, output, fps)
            let result = AVURLAsset(url: output)
            let length = try await result.load(.duration).seconds
            let tracks = try await result.loadTracks(withMediaType: .video)
            let audio = try await result.loadTracks(withMediaType: .audio)
            guard tracks.count == 1, audio.count == 1, abs(length - Double(count)/Double(fps)) < 0.04 else {
                throw CaptureError("Unexpected video duration or missing media track.")
            }
            if mode != .incident, try await audio[0].load(.timeRange).duration.seconds < length - 0.08 {
                throw CaptureError("The audio ends before the recording.")
            }
            print("Verified \(width)×\(height), \(fps) fps, \(length) seconds, H.264 and AAC")
            try makeLoop(frames, fps, mode, directory.appendingPathComponent("loop.gif"))
        } catch {
            FileHandle.standardError.write(Data("Movie encoding failed: \(error.localizedDescription)\n".utf8))
            exit(1)
        }
    }

    // Godot can produce a valid WAV full of zeros when muted.
    static func audible(_ url: URL, during span: Range<Double>) -> Bool {
        guard FileManager.default.fileExists(atPath: url.path),
              let file = try? AVAudioFile(forReading: url),
              let buffer = AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: 8192) else { return false }
        do {
            let rate = file.processingFormat.sampleRate
            let start = AVAudioFramePosition(span.lowerBound * rate)
            let end = min(file.length, AVAudioFramePosition(span.upperBound * rate))
            guard start < end else { return false }
            file.framePosition = start
            while file.framePosition < end {
                let remaining = end - file.framePosition
                let count = min(AVAudioFramePosition(buffer.frameCapacity), remaining)
                try file.read(into: buffer, frameCount: AVAudioFrameCount(count))
                guard buffer.frameLength > 0, let channels = buffer.floatChannelData else { return false }
                for c in 0..<Int(buffer.format.channelCount) {
                    for i in 0..<Int(buffer.frameLength) where abs(channels[c][i]) > 0.005 { return true }
                }
            }
        } catch { return false }
        return false
    }

    static func makeLoop(_ images: [URL], _ fps: Int32, _ mode: Recording, _ output: URL) throws {
        let clip = mode.excerpt
        let count = (clip.duration * 12 + 50) / 100
        guard (clip.start + clip.duration) * Int(fps) <= images.count * 100 else {
            throw CaptureError("Not enough frames for the README loop.")
        }
        // Keep the 12 fps motion and exact clip length, reducing resolution only if necessary.
        for w in stride(from: clip.width, through: 400, by: -40) {
            let h = w * height / width
            let data = NSMutableData()
            guard let gif = CGImageDestinationCreateWithData(data, "com.compuserve.gif" as CFString, count, nil),
                  let canvas = CGContext(data: nil, width: w, height: h, bitsPerComponent: 8, bytesPerRow: 0,
                    space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)
            else { throw CaptureError("Cannot create GIF encoder.") }
            canvas.interpolationQuality = .high
            CGImageDestinationSetProperties(gif, [kCGImagePropertyGIFDictionary:
                [kCGImagePropertyGIFLoopCount: 0]] as CFDictionary)
            // Round cumulative times to alternate 80 and 90 ms delays without timing drift.
            func tick(_ i: Int) -> Int { (i * clip.duration + count / 2) / count }
            for i in 0..<count {
                try autoreleasepool {
                    let index = min(images.count - 1, ((clip.start + tick(i)) * Int(fps) + 50) / 100)
                    guard let source = CGImageSourceCreateWithURL(images[index] as CFURL, nil),
                          let image = CGImageSourceCreateImageAtIndex(source, 0, nil)
                    else { throw CaptureError("Cannot decode frame \(index) for GIF.") }
                    canvas.draw(image, in: CGRect(x: 0, y: 0, width: w, height: h))
                    guard let scaled = canvas.makeImage() else { throw CaptureError("Cannot resize GIF frame.") }
                    let delay = Double(tick(i + 1) - tick(i)) / 100
                    CGImageDestinationAddImage(gif, scaled, [kCGImagePropertyGIFDictionary:
                        [kCGImagePropertyGIFDelayTime: delay]] as CFDictionary)
                }
            }
            guard CGImageDestinationFinalize(gif) else { throw CaptureError("Cannot finalize GIF.") }
            if data.length > 6 * 1024 * 1024 { continue }
            guard let loop = CGImageSourceCreateWithData(data, nil), CGImageSourceGetCount(loop) == count,
                  let last = CGImageSourceCreateImageAtIndex(loop, count - 1, nil),
                  last.width == w, last.height == h else { throw CaptureError("Invalid GIF output.") }
            try data.write(to: output, options: .atomic)
            print("Verified GIF \(w)×\(h), \(count) frames, \(data.length) bytes")
            return
        }
        throw CaptureError("README GIF exceeds 6 MiB.")
    }

    static func frame(_ url: URL, _ pool: CVPixelBufferPool) throws -> CVPixelBuffer {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            throw CaptureError("Cannot decode \(url.lastPathComponent)")
        }
        var pixelBuffer: CVPixelBuffer?
        guard CVPixelBufferPoolCreatePixelBuffer(nil, pool, &pixelBuffer) == kCVReturnSuccess,
              let buffer = pixelBuffer else { throw CaptureError("Cannot allocate video frame.") }
        CVPixelBufferLockBaseAddress(buffer, [])
        defer { CVPixelBufferUnlockBaseAddress(buffer, []) }
        let flags = CGBitmapInfo.byteOrder32Little.rawValue | CGImageAlphaInfo.premultipliedFirst.rawValue
        guard let context = CGContext(data: CVPixelBufferGetBaseAddress(buffer), width: width, height: height,
                bitsPerComponent: 8, bytesPerRow: CVPixelBufferGetBytesPerRow(buffer),
                space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: flags) else {
            throw CaptureError("Cannot create RGB context.")
        }
        // Retina viewports can produce larger source images.
        context.interpolationQuality = .high
        context.setBlendMode(.copy)
        context.draw(image, in: CGRect(x: 0, y: 0, width: width, height: height))
        return buffer
    }

    static func encode(_ frames: [URL], _ sound: URL, _ output: URL, _ fps: Int32) async throws {
        let asset = AVURLAsset(url: sound)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first else {
            throw CaptureError("Cannot read the audio track.")
        }
        let reader = try AVAssetReader(asset: asset)
        let source = AVAssetReaderTrackOutput(track: track, outputSettings: [AVFormatIDKey: kAudioFormatLinearPCM])
        reader.add(source)
        let writer = try AVAssetWriter(outputURL: output, fileType: .mp4)
        writer.shouldOptimizeForNetworkUse = true
        let video = AVAssetWriterInput(mediaType: .video, outputSettings: [
            AVVideoCodecKey: AVVideoCodecType.h264,
            AVVideoWidthKey: width, AVVideoHeightKey: height,
            AVVideoCompressionPropertiesKey: [
                AVVideoAverageBitRateKey: 10_000_000,
                AVVideoExpectedSourceFrameRateKey: Int(fps),
                AVVideoMaxKeyFrameIntervalKey: Int(fps),
                AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel
            ]
        ])
        let pixels = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: video, sourcePixelBufferAttributes: [
            kCVPixelBufferPixelFormatTypeKey as String: kCVPixelFormatType_32BGRA,
            kCVPixelBufferWidthKey as String: width, kCVPixelBufferHeightKey as String: height,
            kCVPixelBufferCGImageCompatibilityKey as String: true,
            kCVPixelBufferCGBitmapContextCompatibilityKey as String: true
        ])
        let audio = AVAssetWriterInput(mediaType: .audio, outputSettings: [
            AVFormatIDKey: kAudioFormatMPEG4AAC, AVSampleRateKey: 48000,
            AVNumberOfChannelsKey: 2, AVEncoderBitRateKey: 192000
        ])
        guard writer.canAdd(video), writer.canAdd(audio) else { throw CaptureError("Required codecs unavailable.") }
        writer.add(video)
        writer.add(audio)
        guard writer.startWriting(), reader.startReading() else {
            throw writer.error ?? reader.error ?? CaptureError("Cannot start encoding.")
        }
        writer.startSession(atSourceTime: .zero)
        guard let pool = pixels.pixelBufferPool else { throw CaptureError("No video pixel buffer pool.") }
        let end = CMTime(value: Int64(frames.count), timescale: fps)
        var i = 0, audioDone = false, lastProgress = Date()
        // Interleave input to avoid blocking either stream when the writer is full.
        while i < frames.count || !audioDone {
            var progressed = false
            if i < frames.count && video.isReadyForMoreMediaData {
                try autoreleasepool {
                    let buffer = try frame(frames[i], pool)
                    guard pixels.append(buffer, withPresentationTime: CMTime(value: Int64(i), timescale: fps)) else {
                        throw writer.error ?? CaptureError("Cannot append frame \(i).")
                    }
                }
                i += 1
                if i == frames.count { video.markAsFinished() }
                progressed = true
            }
            if !audioDone && audio.isReadyForMoreMediaData {
                if let sample = source.copyNextSampleBuffer(), CMSampleBufferGetPresentationTimeStamp(sample) < end {
                    guard audio.append(sample) else { throw writer.error ?? CaptureError("Cannot append audio.") }
                } else {
                    if reader.status == .failed { throw reader.error ?? CaptureError("Audio decoding failed.") }
                    audio.markAsFinished()
                    audioDone = true
                }
                progressed = true
            }
            if progressed { lastProgress = Date() }
            else {
                guard writer.status == .writing, Date().timeIntervalSince(lastProgress) < 30 else {
                    throw writer.error ?? CaptureError("Encoder stalled.")
                }
                try await Task.sleep(nanoseconds: 2_000_000)
            }
        }
        writer.endSession(atSourceTime: end)
        await writer.finishWriting()
        guard writer.status == .completed else { throw writer.error ?? CaptureError("Cannot finish movie.") }
    }
}
