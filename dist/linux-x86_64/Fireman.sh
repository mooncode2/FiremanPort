#!/usr/bin/env bash
cd "$(dirname "$0")" || exit 1
args=(-force-opengl)
[[ -z ${WAYLAND_DISPLAY:-} ]] || args+=(-popupwindow)
# On Unity 5.3 Linux, forcing screen parameters before startup can skip
# loading PlayerPrefs. Apply overrides once the managed client is running.
while (( $# )); do
    case "$1" in
        -screen-width|-screen-height|-screen-fullscreen)
            if (( $# < 2 )) || [[ ! $2 =~ ^[0-9]{1,4}$ ]]; then
                echo "Invalid display argument: $1" >&2
                exit 2
            fi
            case "$1" in
                -screen-width) export FIREMAN_WIDTH="$2" ;;
                -screen-height) export FIREMAN_HEIGHT="$2" ;;
                -screen-fullscreen) export FIREMAN_FULLSCREEN="$2" ;;
            esac
            shift 2 ;;
        *) args+=("$1"); shift ;;
    esac
done
exec ./Fireman.x86_64 "${args[@]}"
