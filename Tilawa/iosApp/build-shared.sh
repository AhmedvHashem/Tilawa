#!/bin/bash
set -euo pipefail

if [[ ${OVERRIDE_KOTLIN_BUILD_IDE_SUPPORTED:-} == YES ]]; then
    echo "Skipping Kotlin build at the IDE's request"
    exit 0
fi

cd "$SRCROOT/.."
stamp="$BUILT_PRODUCTS_DIR/.tilawa-swift-export"
if [[ ${TILAWA_TOOLCHAIN:-} == NO || ( $CONFIGURATION != Debug && ${TILAWA_TOOLCHAIN:-} != YES ) ]]; then
    rm -f "$stamp"
    exec ./gradlew :shared:embedSwiftExportForXcode
fi

# The native link is expensive. Reuse this SDK's products on Swift-only edits.
# Hash names and contents so deleted Kotlin files invalidate the bridge too.
fingerprint=$(
    {
        echo "$XCODE_VERSION_ACTUAL $SDKROOT $SDK_PRODUCT_BUILD_VERSION $TOOLCHAINS"
        shasum -a 256 kotlin project.yaml gradle/libs.versions.toml iosApp/build-shared.sh
        find shared/src toolchain -type f ! -name '*.md' -print0 | xargs -0 shasum -a 256 | LC_ALL=C sort
    } | shasum -a 256
)
if [[ -f "$stamp" && "$(<"$stamp")" == "$fingerprint" && -f "$BUILT_PRODUCTS_DIR/libShared.a" &&
      -d "$BUILT_PRODUCTS_DIR/Shared.swiftmodule" ]]; then
    echo "Swift Export is up to date"
    exit 0
fi

rm -f "$stamp"
./kotlin do embedSwiftExportForXcode
echo "$fingerprint" > "$stamp"
