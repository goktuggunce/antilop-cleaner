#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p build
signer=build/ReleaseSigner
if [[ ! -x "$signer" || Tools/ReleaseSigner.swift -nt "$signer" ]]; then
    xcrun swiftc Tools/ReleaseSigner.swift -o "$signer"
fi
public_key=$(awk -F '"' '/static let signingKeyBase64 =/ {print $2}' App/ReleaseClient.swift)
xcodebuild -quiet -project AntilopCleaner.xcodeproj -scheme AntilopCleaner \
    -configuration Release -destination 'generic/platform=macOS' \
    -derivedDataPath build ARCHS='arm64 x86_64' ONLY_ACTIVE_ARCH=NO CODE_SIGN_IDENTITY=- build
app=build/Build/Products/Release/AntilopCleaner.app
version=$(plutil -extract CFBundleShortVersionString raw "$app/Contents/Info.plist")
[[ "$version" =~ ^(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$ ]]
codesign --verify --strict --all-architectures '-R=identifier "com.antilopgames.AntilopCleaner"' "$app"
for arch in arm64 x86_64; do
    lipo -verify_arch "$arch" "$app/Contents/MacOS/AntilopCleaner"
done

# Always assemble into a fresh directory so a failed run cannot mix release assets.
work=$(mktemp -d "$PWD/build/package.XXXXXXXX")
stage="$work/volume"
mkdir "$stage" "$work/assets"
ditto "$app" "$stage/AntilopCleaner.app"
ln -s /Applications "$stage/Applications"
image="$work/assets/Antilop-Cleaner-macOS-v$version.dmg"
hdiutil create -quiet -volname 'Antilop Cleaner' -fs HFS+ -srcfolder "$stage" -format UDZO "$image"
hdiutil verify -quiet "$image"
"$signer" sign "$public_key" "$image"
shasum -a 256 "$image" "$image.sig"
