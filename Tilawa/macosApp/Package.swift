// swift-tools-version: 5.9

import PackageDescription

let package = Package(
    name: "TilawaMac",
    platforms: [
        .macOS("15.0")
    ],
    products: [
        .executable(name: "TilawaMac", targets: ["TilawaMac"])
    ],
    dependencies: [
        .package(name: "Shared", path: "../shared/build/SwiftPackage/Release"),
        .package(url: "https://github.com/getsentry/sentry-cocoa.git", exact: "9.35.0")
    ],
    targets: [
        .executableTarget(
            name: "InteropSmoke",
            dependencies: [.product(name: "SharedLibrary", package: "Shared")],
            path: "Sources/InteropSmoke"
        ),
        .executableTarget(
            name: "TilawaMac",
            dependencies: [
                .product(name: "SharedLibrary", package: "Shared"),
                .product(name: "SentrySPM", package: "sentry-cocoa"),
                "Sparkle",
            ],
            path: "Sources/TilawaMac",
            resources: [
                .process("Resources")
            ],
            // SwiftPM's default build system stamps the deployment target as the
            // SDK version, so AppKit runs the app in pre-macOS 26 compatibility
            // mode: no Liquid Glass sidebar, toolbar or controls. Declare the
            // macOS 26 SDK the app is designed for; the floor stays macOS 15.
            linkerSettings: [
                .unsafeFlags([
                    "-Xlinker", "-platform_version", "-Xlinker", "macos", "-Xlinker", "15.0",
                    "-Xlinker", "26.0",
                    "-Xlinker", "-rpath", "-Xlinker", "@executable_path/../Frameworks",
                ]),
                // Unpackaged `dev-mac.sh` launches the debug binary beside SwiftPM's Sparkle.framework.
                .unsafeFlags(
                    ["-Xlinker", "-rpath", "-Xlinker", "@executable_path"],
                    .when(configuration: .debug)
                ),
            ]
        ),
        // Native feature tests, mirroring Sources/TilawaMac's folders. Run with `swift test`.
        .testTarget(
            name: "TilawaMacTests",
            dependencies: ["TilawaMac", .product(name: "SharedLibrary", package: "Shared")],
            path: "Tests/TilawaMacTests"
        ),
        // Signed in-app updates for notarized direct macOS builds (Updates.swift).
        // Uses the official Sparkle 2.10.1 XCFramework zip to avoid cloning its git history.
        .binaryTarget(
            name: "Sparkle",
            url: "https://github.com/sparkle-project/Sparkle/releases/download/2.10.1/Sparkle-for-Swift-Package-Manager.zip",
            checksum: "4c2e48a3e50ebcc2c88a58a4c7264a1a99c3c31857ce754357afb9cdb323022a"
        ),
    ]
)
