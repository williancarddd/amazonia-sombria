#!/usr/bin/env bash
set -euo pipefail

repo_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
project="$repo_root/src/AmazoniaSombria.Client/AmazoniaSombria.Client.csproj"
icon="$repo_root/Content/UI/Icons/app_icon.png"
data_root="${XDG_DATA_HOME:-${HOME}/.local/share}"
applications_dir="$data_root/applications"
desktop_file="$applications_dir/com.amazoniasombria.game.desktop"

if [[ ! -f "$icon" ]]; then
    printf 'Application icon not found: %s\n' "$icon" >&2
    exit 1
fi

mkdir -p "$applications_dir"
cat > "$desktop_file" <<EOF
[Desktop Entry]
Type=Application
Name=Amazonia Sombria
Comment=Jogo de aventura
Exec=dotnet run --project "$project"
Path=$repo_root
Icon=$icon
Terminal=false
Categories=Game;
StartupWMClass=com.amazoniasombria.game
EOF

printf 'Installed desktop entry: %s\n' "$desktop_file"
