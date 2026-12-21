#!/usr/bin/env bash
# Build natively. No sudo, no system-wide SDK installation, no Windows outputs.
set -euo pipefail
cd "$(dirname "$0")"
case "$(uname -s)-$(uname -m)" in
  Darwin-arm64) rid=osx-arm64 ;;
  Darwin-x86_64) rid=osx-x64 ;;
  Linux-x86_64) rid=linux-x64 ;;
  Linux-aarch64) rid=linux-arm64 ;;
  *) echo "Unsupported platform"; exit 1 ;;
esac
export DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet run --project Tests -c Release
rev=f40cf03f80cdb7e741d43e53b7e706e8c1394bcf
cache="$PWD/.cache/$rev"
mkdir -p "$cache" out
for file in miniaudio.h LICENSE; do
  if [[ ! -s "$cache/$file" ]]; then
    curl -fsSL --retry 3 "https://raw.githubusercontent.com/mackron/miniaudio/$rev/$file" -o "$cache/$file.tmp"
    mv "$cache/$file.tmp" "$cache/$file"
  fi
done
stage=$(mktemp -d "$PWD/out/build.XXXXXXXX")
if [[ "$rid" == osx-* ]]; then
  app="$stage/SoundAmp.app"
  target="$app/Contents/MacOS"
  resources="$app/Contents/Resources"
  mkdir -p "$target" "$resources"
  cp Info.plist "$app/Contents/"
  lib=libsoundamp_audio.dylib
  cc -std=c11 -O2 -fvisibility=hidden -I"$cache" -dynamiclib native/audio.c -o "$stage/$lib" \
    -framework CoreAudio -framework AudioToolbox -framework CoreFoundation -lpthread -lm
  clang -fobjc-arc -fvisibility=hidden -dynamiclib native/zvuk.m -o "$target/libsoundamp_web.dylib" \
    -framework AppKit -framework WebKit
else
  target="$stage/SoundAmp"
  resources="$target"
  lib=libsoundamp_audio.so
  cc -std=gnu11 -O2 -fvisibility=hidden -I"$cache" -fPIC -shared native/audio.c -o "$stage/$lib" -ldl -lpthread -lm
fi
if [[ "$rid" == osx-* ]]; then
  # Keep managed DLLs out of Contents/MacOS. Only the apphost and native
  # dependencies belong here. Do not trim reflection-based UI or tag readers.
  publish="$stage/publish"
  dotnet publish SoundAmp.Desktop -r "$rid" --self-contained true -c Release -o "$publish" \
    -p:PublishSingleFile=true -p:PublishTrimmed=false -p:IncludeNativeLibrariesForSelfExtract=false \
    -p:DebugType=None -p:DebugSymbols=false
  # Stage an explicit allowlist, including when a project reference emits its own symbols.
  cp "$publish/SoundAmp" "$publish"/*.dylib "$target/"
  chmod 755 "$target/SoundAmp"
else
  dotnet publish SoundAmp.Desktop -r "$rid" --self-contained true -c Release -o "$target"
fi
cp "$stage/$lib" "$target/"
cp "$cache/LICENSE" "$resources/miniaudio-LICENSE.txt"
if [[ -f ../LICENSE ]]; then cp ../LICENSE "$resources/SoundAmp-LICENSE.txt"; fi
cp NOTICE.md "$resources/"
if [[ "$rid" == osx-* ]]; then
  plutil -lint "$app/Contents/Info.plist"
  for binary in "$target"/*; do
    file "$binary" | grep -q 'Mach-O' || { echo "Unexpected non-native file: $binary"; exit 1; }
  done
  # Keep valid vendor signatures. Only local or altered binaries need ad-hoc signing.
  for binary in "$target"/*.dylib; do
    if ! codesign --verify --strict "$binary" 2>/dev/null; then
      codesign --force --timestamp=none --sign - "$binary"
    fi
  done
  codesign --force --timestamp=none --sign - "$app"
  codesign --verify --deep --strict --verbose=2 "$app"
fi
"$target/SoundAmp" --audio-check
if [[ "${1:-}" == --ui-check ]]; then
  if [[ "$rid" == linux-* ]]; then
    xvfb-run -a "$target/SoundAmp" --ui-check
  else
    "$target/SoundAmp" --ui-check
  fi
fi
if [[ "$rid" == osx-* ]]; then
  artifact="$PWD/out/SoundAmp-$rid.zip"
  ditto -c -k --keepParent "$app" "$stage/mac.zip"
  mv -f "$stage/mac.zip" "$artifact"
else
  artifact="$PWD/out/SoundAmp-Local-$rid.tar.gz"
  tar -czf "$artifact" -C "$stage" SoundAmp
fi
(cd out && shasum -a 256 "$(basename "$artifact")" > "$(basename "$artifact").sha256")
echo "Ready $artifact"
echo "Local app $target/SoundAmp"
if [[ "$rid" == osx-* ]]; then printf '%s\n' "$app" > "out/latest-$rid.txt"; fi
