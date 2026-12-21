#!/usr/bin/env bash
# Build from source and install into the current user's Applications folder.
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -s)" != Darwin ]]; then echo "Этот скрипт предназначен для macOS."; exit 1; fi
if ! xcode-select -p >/dev/null 2>&1 || ! xcrun --find clang >/dev/null 2>&1; then
  echo "Установите инструменты Apple командой xcode-select --install и повторите запуск."
  exit 1
fi
case "$(uname -m)" in
  arm64) arch=arm64 ;;
  x86_64) arch=x64 ;;
  *) echo "Архитектура Mac не поддерживается"; exit 1 ;;
esac
export DOTNET_CLI_TELEMETRY_OPTOUT=1
sdk="$HOME/Library/Caches/SoundAmp-Local/dotnet-$arch"
if ! command -v dotnet >/dev/null || ! dotnet --list-sdks | grep -q '^10\.'; then
  if [[ ! -x "$sdk/dotnet" ]] || ! "$sdk/dotnet" --list-sdks | grep -q '^10\.'; then
    echo "Загружаю .NET SDK 10 от Microsoft в $sdk"
    mkdir -p "$sdk"
    script=$(mktemp -t soundamp-dotnet)
    curl --fail --silent --show-error --location --retry 3 https://dot.net/v1/dotnet-install.sh -o "$script"
    bash "$script" --channel 10.0 --architecture "$arch" --install-dir "$sdk" --no-path
  fi
  export DOTNET_ROOT="$sdk"
  export PATH="$sdk:$PATH"
fi
apps="$HOME/Applications"
if [[ "${1:-}" == --check-install ]]; then
  apps=$(mktemp -d "$PWD/out-install.XXXXXXXX")
  bash build.sh --ui-check
else
  bash build.sh
fi
source_app=$(cat "out/latest-osx-$arch.txt")
dest="$apps/SoundAmp Local.app"
mkdir -p "$apps"
if [[ -L "$dest" ]]; then echo "Путь назначения является ссылкой, установка остановлена."; exit 1; fi
if [[ -e "$dest" ]]; then
  id=$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$dest/Contents/Info.plist")
  if [[ "$id" != io.github.vandal-ns.soundamp.local ]]; then echo "Этот путь занят другим приложением."; exit 1; fi
  if pgrep -f "$dest/Contents/MacOS/SoundAmp" >/dev/null; then
    echo "Закройте SoundAmp Local и повторите установку."; exit 1
  fi
  previous=$(mktemp -d "$apps/SoundAmp-backup.XXXXXXXX")
  mv "$dest" "$previous/"
  echo "Предыдущая версия сохранена в $previous"
fi
ditto "$source_app" "$dest"
codesign --verify --deep --strict "$dest"
echo "Установлено в $dest"
if [[ "${1:-}" == --check-install ]]; then
  "$dest/Contents/MacOS/SoundAmp" --audio-check
else
  open "$dest"
fi
