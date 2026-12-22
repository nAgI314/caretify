// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "Caretify",
    platforms: [.macOS(.v12)],
    targets: [
        .executableTarget(name: "Caretify", path: "Sources/Caretify"),
    ]
)
