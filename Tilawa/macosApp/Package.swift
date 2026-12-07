// swift-tools-version: 5.9

import PackageDescription

let package = Package(
    name: "TilawaMac",
    platforms: [
        .macOS(.v13)
    ],
    products: [
        .executable(name: "TilawaMac", targets: ["TilawaMac"])
    ],
    targets: [
        .executableTarget(
            name: "InteropSmoke",
            dependencies: ["Shared"],
            path: "Sources/InteropSmoke"
        ),
        .executableTarget(
            name: "TilawaMac",
            dependencies: ["Shared", "Sentry", "Sparkle"],
            path: "Sources/TilawaMac",
            resources: [
                .process("Resources")
            ],
            // SwiftPM's default build system stamps the deployment target as the
            // SDK version, so AppKit runs the app in pre-macOS 26 compatibility
            // mode: no Liquid Glass sidebar, toolbar or controls. Declare the
            // macOS 26 SDK the app is designed for; the floor stays macOS 13.
            linkerSettings: [
                .unsafeFlags([
                    "-Xlinker", "-platform_version", "-Xlinker", "macos", "-Xlinker", "13.0",
                    "-Xlinker", "26.0",
                    "-Xlinker", "-rpath", "-Xlinker", "@executable_path/../Frameworks",
                ]),
                // Unpackaged `dev-mac.sh` launches the debug binary beside SwiftPM's Sparkle.framework.
                .unsafeFlags(
                    ["-Xlinker", "-rpath", "-Xlinker", "@executable_path"],
                    .when(configuration: .debug)
                ),
                // Sentry's C++ crash handler.
                .linkedLibrary("c++"),
            ]
        ),
        // Opt-in crash reports and release health (Diagnostics.swift). The release
        // XCFramework sentry-cocoa's own manifest points at: depending on that
        // package instead clones its whole git history.
        .binaryTarget(
            name: "Sentry",
            url: "https://github.com/getsentry/sentry-cocoa/releases/download/9.35.0/Sentry.xcframework.zip",
            checksum: "6c460f79c18f8dc2c694f8367e2a5d5edb0e54e4f9a4cfe5ea6c7f9d21fc242b"
        ),
        // Signed in-app updates for notarized direct macOS builds (Updates.swift).
        // Uses the official Sparkle 2.10.1 XCFramework zip to avoid cloning its git history.
        .binaryTarget(
            name: "Sparkle",
            url: "https://github.com/sparkle-project/Sparkle/releases/download/2.10.1/Sparkle-for-Swift-Package-Manager.zip",
            checksum: "4c2e48a3e50ebcc2c88a58a4c7264a1a99c3c31857ce754357afb9cdb323022a"
        ),
        .binaryTarget(
            name: "Shared",
            path: "../shared/build/XCFrameworks/release/Shared.xcframework"
        ),
    ]
)
