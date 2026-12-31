#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
rev=72db197125ab29f1ef3bec4066884ec0e10851c8
sha=e4978b4701cba7e429789c8db51af32c8b0032f85f51c140def49556eafd867d
archive=work/libchdr-$rev.tar.gz
mkdir -p work dist/runtime
if [ ! -f "$archive" ]; then
    curl -fLsS "https://codeload.github.com/rtissera/libchdr/tar.gz/$rev" -o "$archive.tmp"
    mv "$archive.tmp" "$archive"
fi
echo "$sha  $archive" | sha256sum -c -
tar -xzf "$archive" -C work
vendor=work/libchdr-$rev
"${CC:-x86_64-w64-mingw32-gcc}" -std=gnu11 -O2 -shared -static -static-libgcc -s \
    -I"$vendor/include" native/chd.c "$vendor/unity.c" -o dist/runtime/ki_chd.build.dll
mv -f dist/runtime/ki_chd.build.dll dist/runtime/ki_chd.dll
