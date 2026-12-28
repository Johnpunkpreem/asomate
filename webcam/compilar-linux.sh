#!/bin/bash
# Compila para Linux de PC y Raspberry Pi de 64 bits, y pasa las pruebas; todo a la vez.
# Deja los programas en dist-linux/. Compila en ~/asomate-compilar, no en webcam/target.
# Requiere Rust y, en Debian:  apt install build-essential clang libclang-dev g++-aarch64-linux-gnu
#                              rustup target add aarch64-unknown-linux-gnu
set -eu
aqui=$(cd "$(dirname "$0")" && pwd)
base=$HOME/asomate-compilar
arm=aarch64-unknown-linux-gnu
export PATH="$HOME/.cargo/bin:$PATH"
export CARGO_TARGET_AARCH64_UNKNOWN_LINUX_GNU_LINKER=aarch64-linux-gnu-gcc
export BINDGEN_EXTRA_CLANG_ARGS_aarch64_unknown_linux_gnu="--sysroot=/usr/aarch64-linux-gnu -I/usr/aarch64-linux-gnu/include"

mkdir -p "$base/codigo"
rm -rf "$base/codigo/src"
cp -r "$aqui/src" "$aqui/modelo" "$aqui/Cargo.toml" "$aqui/Cargo.lock" "$base/codigo/"
cd "$base/codigo"
cargo fetch --locked
hilos=$(( $(nproc) / 3 )); [ "$hilos" -gt 0 ] || hilos=1
nice cargo test --release --locked -j $hilos --target-dir "$base/pruebas" >"$base/pruebas.log" 2>&1 & a=$!
nice cargo build --release --locked -j $hilos --target-dir "$base/pc" >"$base/pc.log" 2>&1 & b=$!
nice cargo build --release --locked -j $hilos --target $arm --target-dir "$base/arm" >"$base/arm.log" 2>&1 & c=$!
mal=0
wait $a || { mal=1; tail -30 "$base/pruebas.log"; }
wait $b || { mal=1; tail -30 "$base/pc.log"; }
wait $c || { mal=1; tail -30 "$base/arm.log"; }
[ $mal = 0 ] || { echo "Fallo; no se cambio dist-linux." >&2; exit 1; }
grep 'test result' "$base/pruebas.log"
mkdir -p "$aqui/dist-linux/x86_64" "$aqui/dist-linux/aarch64"
cp "$base/pc/release/asomate-webcam" "$aqui/dist-linux/x86_64/asomate-webcam"
cp "$base/arm/$arm/release/asomate-webcam" "$aqui/dist-linux/aarch64/asomate-webcam"
echo "Listo: $aqui/dist-linux"
