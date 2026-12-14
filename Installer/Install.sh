#!/bin/sh
set -eu
cd "$(dirname "$0")"
printf 'Choose [1] New installation or [2] Update an older version [1] '
IFS= read -r mode
case "$mode" in
  1|'') ;;
  2) echo "Close the game, server and HD generator. Choose the existing Reborn folder. Saves and settings will be backed up." ;;
  *) echo "Choose 1 or 2."; exit 1 ;;
esac
printf 'Install folder [%s/Games/Voyage Century Reborn] ' "$HOME"
IFS= read -r dest
dest=${dest:-"$HOME/Games/Voyage Century Reborn"}
case "$dest" in /*) ;; *) echo "Use an absolute path."; exit 1 ;; esac
if [ "$mode" = 2 ]; then
  if [ ! -f "$dest/installed.local" ]; then echo "Select an existing Voyage Century Reborn installation."; exit 1; fi
  exec ./payload/Tools/ImportAssets --update "$dest"
fi
if [ -e "$dest" ]; then echo "Use a fresh destination. Existing saves are left untouched."; exit 1; fi
printf 'Path to your original English 0.70 voyage folder '
IFS= read -r source
printf 'Textures [1] Original, [2] Generate locally in background (allow 7 GB extra), [3] Import HD pack (12 GB extra) [1] '
IFS= read -r choice
hd=''
case "$choice" in
  1|''|2) ;;
  3) printf 'Path to unpacked OpenVCO-HD '
     IFS= read -r hd
     if [ -z "$hd" ] || [ ! -f "$hd/hd-manifest.tsv" ]; then echo "Missing hd-manifest.tsv"; exit 1; fi ;;
  *) echo "Choose 1, 2 or 3."; exit 1 ;;
esac
mkdir -p "$dest"
cp -R ./payload/. "$dest/"
cd "$dest"
./Tools/ImportAssets --source "$source" --hd "${hd:--}"
if [ "$choice" = 2 ]; then
  nohup ./Tools/GenerateHD --background </dev/null >/dev/null 2>&1 &
  echo 'HD generation may take hours. Play now and check progress in Settings > Generate HD.'
fi
printf 'Installed in %s\n' "$dest"
