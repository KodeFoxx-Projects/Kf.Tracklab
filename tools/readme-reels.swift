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
func hero(_ still:CGImage,_ frame:Int,_ total:Int,_ versionLabel:String) -> CGImage {
    render(960,352) { c in
        let dark=CGColor(red:0.043,green:0.052,blue:0.09,alpha:1)
        c.setFillColor(dark)
        c.fill(CGRect(x:0,y:0,width:960,height:352))
        // Retain the centre of the race framing, clear of the film's lower thirds.
        let viewport: CGRect
        if frame<10 { viewport=CGRect(x:176,y:-159,width:936,height:585) }
        else if frame>=29 { viewport=CGRect(x:190,y:-86,width:894,height:559) }
        else { viewport=CGRect(x:267,y:-48,width:740,height:462.5) }
        c.draw(still,in:viewport)
        let gradient=CGGradient(colorsSpace:rgb,colors:[dark,dark.copy(alpha:0)!] as CFArray,locations:nil)!
        c.drawLinearGradient(gradient,start:CGPoint(x:300,y:0),end:CGPoint(x:426,y:0),options:[])
        c.setFillColor(dark)
        c.fill(CGRect(x:0,y:0,width:302,height:352))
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
        for i in 0..<4 { bar(34+CGFloat(i)*13,254,8,17,i==3 ? white:red,8) }
        label(versionLabel,106,256,inter,15,white,2)
        label("TRACKLAB",30,146,display,84,white,-1)
        label("Circuit designer  /  Hotlap",37,100,inter,19,white)
        bar(338,0,4,352,red,72)
        bar(348,0,1.5,352,white,72)
        bar(0,0,960*CGFloat(frame+1)/CGFloat(total),4,red)
    }
}
if CommandLine.arguments.contains("--marshals") {
    try loop("marshals",pngSeries("Marshals"),760,20)
    exit(0)
}
let versionLabel=try checkedVersionLabel()
let intro=movie("Intro")
let incident=movie("Incident")
let tv=movie("Broadcast")
// The original shot times are relative to the film, after the 72-frame studio ident.
let studio = 72.0 / 30.0
let introLength = try await intro.asset.load(.duration).seconds
guard abs(introLength - (studio + 17.5 + 1.1)) < 0.04 else {
    fatalError("Regenerate the 21-second intro with bash tools/capture-intro.sh intro")
}
var shots=[CGImage]()
for (film,base,n,rate) in [(intro,studio+5.04,10,14.0),(intro,studio+8.52,9,15.0),
                           (intro,studio+9.24,10,15.0),(tv,0.22,15,11.0)] {
    for i in 0..<n {
        let source=try await sample(film,base+Double(i)/rate)
        shots.append(hero(source,shots.count,44,versionLabel))
    }
}
try loop("tracklab",shots,960)
try loop("workshop",pngSeries("Workshop"),800)
try loop("garage",pngSeries("Showroom"),580)
var rescue=[CGImage]()
for i in 0..<36 {
    let frame=try await sample(incident,13.2+Double(i)*0.20)
    rescue.append(frame)
}
try loop("tow",rescue,560)
