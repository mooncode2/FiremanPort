#!/bin/sh
set -eu
cd -- "$(dirname -- "$0")"
exec ./Fireman.x86_64 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 "$@"
