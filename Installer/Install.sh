#!/bin/sh
set -eu
cd "$(dirname "$0")"
printf 'Install folder [%s/Games/Voyage Century Reborn] ' "$HOME"
IFS= read -r dest
dest=${dest:-"$HOME/Games/Voyage Century Reborn"}
case "$dest" in /*) ;; *) echo "Use an absolute path."; exit 1 ;; esac
if [ -e "$dest" ]; then echo "Use a fresh destination. Existing saves are left untouched."; exit 1; fi
printf 'Path to your original English 0.70 voyage folder '
IFS= read -r source
printf 'Path to unpacked OpenVCO-HD (Enter to skip) '
IFS= read -r hd
mkdir -p "$dest"
cp -R ./payload/. "$dest/"
cd "$dest"
./Tools/ImportAssets --source "$source" --hd "${hd:--}"
printf 'Installed in %s\n' "$dest"
