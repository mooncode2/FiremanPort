#!/bin/sh
set -eu

# Простой скрипт для порта Magma игр на Linux

APK_FILE="${1:-}"
GAME_NAME="${2:-MagmaGame}"
WIDTH="${3:-960}"
HEIGHT="${4:-540}"

if [ -z "$APK_FILE" ] || [ ! -f "$APK_FILE" ]; then
    echo "Usage: $0 <apk-file> [game-name] [width] [height]"
    echo ""
    echo "Examples:"
    echo "  $0 /path/to/fireman.apk"
    echo "  $0 /path/to/fireman.apk Fireman 1280 720"
    exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
OUTPUT_DIR="$SCRIPT_DIR/../dist/ports/$GAME_NAME"

exec python3 "$SCRIPT_DIR/port_magma.py" \
    "$APK_FILE" \
    "$SCRIPT_DIR/../dist/linux-x86_64" \
    "$OUTPUT_DIR" \
    --width "$WIDTH" --height "$HEIGHT"