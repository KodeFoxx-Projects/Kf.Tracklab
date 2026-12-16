// Run from the repository root on macOS, after the captures in docs/Release.md.
import AVFoundation
import CoreText
import Foundation
import ImageIO

func path(_ name:String) -> URL { URL(fileURLWithPath:name) }

// The published downloads can still be on the previous release. Label new
// footage from the build ID checked against the game and both export presets.
func checkedVersionLabel() throws -> String {
    let check=Process()
    let output=Pipe()
    check.executableURL=path("/usr/bin/env")
    check.arguments=["node","tools/version.mjs","check"]
    check.standardOutput=output
    try check.run()
    let data=output.fileHandleForReading.readDataToEndOfFile()
    check.waitUntilExit()
    let id=String(decoding:data,as:UTF8.self).trimmingCharacters(in:.whitespacesAndNewlines)
    guard check.terminationStatus==0, let dash=id.firstIndex(of:"-"), dash>id.startIndex else {
        FileHandle.standardError.write(Data("Cannot label the reel without a verified TrackLab build ID.\n".utf8))
        exit(1)
    }
    return "VERSION  \(id[..<dash])"
}
if CommandLine.arguments.contains("--check-version") {
    print(try checkedVersionLabel())
    exit(0)
}

let rgb=CGColorSpaceCreateDeviceRGB()
func render(_ w:Int,_ h:Int,_ draw:(CGContext)->Void) -> CGImage {
    let c=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,bytesPerRow:0,space:rgb,
        bitmapInfo:CGImageAlphaInfo.noneSkipLast.rawValue)!
    c.interpolationQuality = .high
    draw(c)
    return c.makeImage()!
}
func loop(_ name:String,_ frames:[CGImage],_ initial:Int,_ fps:Int=12) throws {
    let aspect=Double(frames[0].height)/Double(frames[0].width)
    for w in stride(from:initial,through:380,by:-40) {
        let h=Int((Double(w)*aspect).rounded())
        let buf=NSMutableData()
        let encoder=CGImageDestinationCreateWithData(buf,"com.compuserve.gif" as CFString,frames.count,nil)!
        CGImageDestinationSetProperties(encoder,[kCGImagePropertyGIFDictionary:[kCGImagePropertyGIFLoopCount:0]] as CFDictionary)
        for (i,picture) in frames.enumerated() {
            autoreleasepool {
                let frame=render(w,h) { $0.draw(picture,in:CGRect(x:0,y:0,width:w,height:h)) }
                let ticks=(100*(i+1)+fps/2)/fps-(100*i+fps/2)/fps
                CGImageDestinationAddImage(encoder,frame,[kCGImagePropertyGIFDictionary:
                    [kCGImagePropertyGIFDelayTime:Double(ticks)/100]] as CFDictionary)
            }
        }
        precondition(CGImageDestinationFinalize(encoder))
        if buf.length>6*1024*1024 { continue }
        let source=CGImageSourceCreateWithData(buf,nil)!
        precondition(CGImageSourceGetCount(source)==frames.count)
        try (buf as Data).write(to:path("docs/media/\(name).gif"),options:.atomic)
        print("\(name) · \(frames.count) frames · \(w)×\(h) · \(buf.length) bytes")
        return
    }
    fatalError("Check GIF size for \(name)")
}
func pngSeries(_ folder:String) -> [CGImage] {
    (0..<60).map { i in
        let url=path(String(format:"Builds/%@/%03d.png",folder,i))
        guard let input=CGImageSourceCreateWithURL(url as CFURL,nil),
              let image=CGImageSourceCreateImageAtIndex(input,0,nil) else {
            fatalError("Missing or unreadable frame \(url.lastPathComponent) in \(folder)")
        }
        return image
    }
}
func movie(_ name:String) -> AVAssetImageGenerator {
    let gen=AVAssetImageGenerator(asset:AVURLAsset(url:path("Builds/TrackLab-\(name).mp4")))
    gen.requestedTimeToleranceBefore = .zero
    gen.requestedTimeToleranceAfter = .zero
    return gen
}
func sample(_ film:AVAssetImageGenerator,_ time:Double) async throws -> CGImage {
    let result=try await film.image(at:CMTime(seconds:time,preferredTimescale:600))
    return result.image
}
let display=CGFont(CGDataProvider(url:path("Assets/BarlowCondensed-SemiBoldItalic.ttf") as CFURL)!)!
let inter=CGFont(CGDataProvider(url:path("Assets/Inter.ttf") as CFURL)!)!
let white=CGColor(gray:1,alpha:1)
let red=CGColor(red:0.99,green:0.10,blue:0.16,alpha:1)
struct Shot {
    let start:Int, x:CGFloat, y:CGFloat, zoom:CGFloat, angle:String
}
func hero(_ still:CGImage,_ shot:Shot,_ index:Int,_ versionLabel:String) -> CGImage {
    render(960,376) { c in
        let dark=CGColor(red:0.043,green:0.052,blue:0.09,alpha:1)
        // Frame the car using coordinates from the top left of the 1280×800 broadcast.
        c.draw(still,in:CGRect(x:658-shot.x*shot.zoom,y:188-(800-shot.y)*shot.zoom,
                               width:1280*shot.zoom,height:800*shot.zoom))
        func bar(_ x:CGFloat,_ y:CGFloat,_ w:CGFloat,_ h:CGFloat,_ colour:CGColor,_ slant:CGFloat=0) {
            c.beginPath()
            c.addLines(between:[CGPoint(x:x,y:y),CGPoint(x:x+w,y:y),CGPoint(x:x+w+slant,y:y+h),CGPoint(x:x+slant,y:y+h)])
            c.closePath()
            c.setFillColor(colour)
            c.fillPath()
        }
        func label(_ text:String,_ x:CGFloat,_ y:CGFloat,_ font:CGFont,_ size:CGFloat,_ tint:CGColor,_ spacing:CGFloat=0) {
            let attrs=[kCTFontAttributeName:CTFontCreateWithGraphicsFont(font,size,nil,nil),
                       kCTForegroundColorAttributeName:tint,kCTKernAttributeName:spacing] as [CFString:Any]
            let line=CTLineCreateWithAttributedString(CFAttributedStringCreate(nil,text as CFString,attrs as CFDictionary))
            c.textPosition=CGPoint(x:x,y:y)
            CTLineDraw(line,c)
        }
        bar(-80,0,393,376,dark,80)
        bar(312,0,5,376,red,80)
        bar(322,0,1.5,376,white,80)
        // The two strokes of the game mark in Assets/TrackLab.svg.
        func stroke(_ points:[(CGFloat,CGFloat)]) {
            c.addLines(between:points.map { CGPoint(x:36+$0.0*0.28,y:313-$0.1*0.28) })
            c.closePath()
            c.setFillColor(red)
            c.fillPath()
        }
        stroke([(16,0),(181,0),(165,32),(101,32),(46,140),(7,140),(62,32),(0,32)])
        stroke([(115,46),(154,46),(123,107),(164,107),(148,140),(68,140)])
        label(versionLabel,108,287,inter,15,white,2)
        label("TRACKLAB",30,175,display,84,white,-1)
        label("Build the circuit. Race it.",37,133,inter,20,white)
        for i in 0..<3 { bar(37+CGFloat(i)*15,52,10,17,i==index ? red:white,6) }
        label(shot.angle,101,54,inter,14,white,2)
    }
}
if CommandLine.arguments.contains("--marshals") {
    try loop("marshals",pngSeries("Marshals"),760,20)
    exit(0)
}
let versionLabel=try checkedVersionLabel()
let tv=movie("Broadcast")
guard abs(try await tv.asset.load(.duration).seconds - 32) < 0.04 else {
    fatalError("Regenerate the 32-second broadcast with bash tools/capture-intro.sh broadcast")
}
// Cut between three angles of the same GT at race speed, sampling every other frame.
let cuts = [
    Shot(start:714,x:704,y:398,zoom:1.24,angle:"TRACKSIDE"),
    Shot(start:884,x:580,y:392,zoom:1.46,angle:"AERIAL"),
    Shot(start:77,x:638,y:394,zoom:0.98,angle:"CHASE")
]
var shots=[CGImage]()
for (index,shot) in cuts.enumerated() {
    for i in 0..<15 {
        let source=try await sample(tv,Double(shot.start+2*i)/30)
        shots.append(hero(source,shot,index,versionLabel))
    }
}
try loop("tracklab",shots,960,15)
if CommandLine.arguments.contains("--hero") { exit(0) }
try loop("workshop",pngSeries("Workshop"),800)
try loop("garage",pngSeries("Showroom"),580)
let incident=movie("Incident")
var rescue=[CGImage]()
for i in 0..<36 {
    let frame=try await sample(incident,13.2+Double(i)*0.20)
    rescue.append(frame)
}
try loop("tow",rescue,560)
