#!/usr/bin/env sh
set -eu

repo_root="$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)"
orbisgl="$repo_root/third_party/OrbisGL"

if [ ! -f "$orbisgl/OrbisGL/OrbisGL.csproj" ]; then
    echo "OrbisGL submodule missing. Run: git submodule update --init --recursive" >&2
    exit 1
fi

if [ ! -f "$orbisgl/SharpGLES/SharpGLES/SharpGLES.csproj" ]; then
    echo "OrbisGL SharpGLES submodule missing. Initialize nested submodules recursively." >&2
    exit 1
fi

if [ ! -f "$orbisgl/ImageSharp/src/ImageSharp/ImageSharp.csproj" ]; then
    echo "OrbisGL ImageSharp submodule missing. Initialize nested submodules recursively." >&2
    exit 1
fi

if [ ! -f "$repo_root/app/OrbisAI.UI/OrbisAI.UI.csproj" ] ||
   [ ! -f "$repo_root/app/OrbisAI.UI/OrbisAIApplication.cs" ]; then
    echo "OrbisAI OrbisGL UI project files are incomplete." >&2
    exit 1
fi

if [ ! -f "$repo_root/package/sce_sys/icon0.png" ]; then
    echo "PS4 icon asset is missing." >&2
    exit 1
fi

echo "OrbisGL UI source and nested dependency paths are present."
echo "This check does not compile the C# project or validate PS4 runtime compatibility."
