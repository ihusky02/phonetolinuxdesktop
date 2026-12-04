#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="1.1.1"
ARCH="$(dpkg --print-architecture 2>/dev/null || echo amd64)"

case "$ARCH" in
    amd64) DOTNET_RID="linux-x64" ;;
    arm64) DOTNET_RID="linux-arm64" ;;
    *)     DOTNET_RID="linux-$ARCH" ;;
esac

STAGE_DIR="${TMPDIR:-/tmp}/phonetolinux-snap-stage"
rm -rf "$STAGE_DIR"
mkdir -p \
    "$STAGE_DIR/app" \
    "$STAGE_DIR/bin" \
    "$STAGE_DIR/meta/gui" \
    "$STAGE_DIR/gnome-platform" \
    "$STAGE_DIR/gpu-2404" \
    "$STAGE_DIR/data-dir/themes" \
    "$STAGE_DIR/data-dir/icons" \
    "$STAGE_DIR/data-dir/sounds"

echo "[1/4] Publishing self-contained .NET 10 application ($DOTNET_RID)..."
dotnet publish "$ROOT_DIR/phonetolinux.csproj" \
    -c Release \
    -r "$DOTNET_RID" \
    --self-contained true \
    --no-restore \
    -o "$STAGE_DIR/app"

# Remove unused multi-platform native runtimes
if [ -d "$STAGE_DIR/app/runtimes" ]; then
    for d in "$STAGE_DIR/app/runtimes"/*; do
        if [ -d "$d" ] && [ "$(basename "$d")" != "$DOTNET_RID" ]; then
            rm -rf "$d"
        fi
    done
fi
# Strip debug symbols (.pdb) to reduce snap size
rm -f "$STAGE_DIR/app"/*.pdb

echo "[2/4] Staging launcher, icon, desktop entry, and snap metadata..."
install -m 755 "$ROOT_DIR/snap/local/phonetolinux-launch" "$STAGE_DIR/bin/phonetolinux-launch"
install -m 644 "$ROOT_DIR/snap/gui/phonetolinuxdesktop.desktop" "$STAGE_DIR/meta/gui/phonetolinuxdesktop.desktop"
install -m 644 "$ROOT_DIR/Assets/icon.png" "$STAGE_DIR/meta/gui/phonetolinuxdesktop.png"

cat > "$STAGE_DIR/meta/snap.yaml" <<EOF
name: phonetolinuxdesktop
title: PhoneToLinux Desktop
version: '${VERSION}'
summary: Desktop client for PhoneToLinux Android integration
description: |
  PhoneToLinux Desktop is a modern Avalonia UI and .NET 10 application for Linux
  that integrates your Android smartphone (including Android 17 / LineageOS 24.0
  and Fairphone 5) directly into your desktop environment.
architectures:
  - ${ARCH}
base: core24
confinement: strict
grade: stable
license: GPL-3.0-only
apps:
  phonetolinuxdesktop:
    command: bin/phonetolinux-launch
    plugs:
      - desktop
      - desktop-legacy
      - wayland
      - x11
      - opengl
      - network
      - network-bind
      - home
      - bluez
      - audio-playback
      - audio-record
      - gsettings
      - gnome-46-2404
      - gpu-2404
      - gtk-3-themes
      - icon-themes
      - sound-themes
plugs:
  gnome-46-2404:
    interface: content
    target: \$SNAP/gnome-platform
    default-provider: gnome-46-2404
  gpu-2404:
    interface: content
    target: \$SNAP/gpu-2404
    default-provider: mesa-2404
  gtk-3-themes:
    interface: content
    target: \$SNAP/data-dir/themes
    default-provider: gtk-common-themes
  icon-themes:
    interface: content
    target: \$SNAP/data-dir/icons
    default-provider: gtk-common-themes
  sound-themes:
    interface: content
    target: \$SNAP/data-dir/sounds
    default-provider: gtk-common-themes
links:
  source-code:
    - https://github.com/ihusky02/phonetolinuxdesktop
  issues:
    - https://github.com/ihusky02/phonetolinuxdesktop/issues
  website:
    - https://github.com/ihusky02/phonetolinuxdesktop
EOF

echo "[3/4] Validating snap skeleton..."
snap pack --check-skeleton "$STAGE_DIR"

OUTPUT_SNAP="$ROOT_DIR/phonetolinuxdesktop_${VERSION}_${ARCH}.snap"
rm -f "$OUTPUT_SNAP"

echo "[4/4] Packing Snap archive -> $OUTPUT_SNAP"
snap pack "$STAGE_DIR" "$ROOT_DIR" --filename "$(basename "$OUTPUT_SNAP")"

ls -lh "$OUTPUT_SNAP"
echo "Snap package created successfully: $OUTPUT_SNAP"
