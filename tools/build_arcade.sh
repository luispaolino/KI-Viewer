#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
cc=${CC:-x86_64-w64-mingw32-gcc}
vendor=third-party/ultracombo
output=${1:-dist/runtime/ki_arcade.dll}
candidate=${output%.dll}.build.dll
mkdir -p dist/runtime
"$cc" -std=gnu11 -O3 -flto -fno-strict-aliasing -shared -static -static-libgcc -I"$vendor" \
 native/arcade.c "$vendor/cpu.c" "$vendor/mem.c" "$vendor/ide.c" \
 "$vendor/dcs.c" "$vendor/adsp.c" "$vendor/rec.c" "$vendor/rec_none.c" "$vendor/disasm.c" \
 "$vendor/game.c" "$vendor/game_ki1.c" "$vendor/game_ki2.c" -lm -o "$candidate"
mv -f "$candidate" "$output"
