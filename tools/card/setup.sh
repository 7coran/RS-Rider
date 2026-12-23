#!/bin/bash
# Makes an empty Ubuntu 24.04 machine with an NVIDIA card (container started with NVIDIA_DRIVER_CAPABILITIES=all) draw for everybody: about four minutes, 60 GB of disk.
#   curl -sL https://raw.githubusercontent.com/7coran/RS-Rider/engine-game/tools/card/setup.sh | bash
# The key it prints and the machine's address on port 8188 go into the file that draw.sh reads. Nothing private is on the machine: code and level come from the public repository.
set -e
export DEBIAN_FRONTEND=noninteractive DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 HOME=/root
apt-get update -qq; apt-get install -y -qq --no-install-recommends dotnet-sdk-10.0 glslang-tools git ca-certificates curl libvulkan1 vulkan-tools ffmpeg python3 python3-zstandard libegl1 libgl1 libx11-6 libxext6 libgomp1 libembree-dev procps >/dev/null
mkdir -p /srv; cd /srv; url=https://github.com/7coran/RS-Rider
[ -d repo.git ] || git clone -q --bare --single-branch -b engine-game $url repo.git
[ -d level ] || { git clone -q --depth 1 -b level --single-branch $url levelsrc; python3 levelsrc/join.py /srv/level; rm -rf levelsrc; }
[ -f key ] || head -c 24 /dev/urandom | base64 | tr -d '+/=' > key
git -C repo.git fetch -q origin engine-game; [ -n "$SERVER" ] || git -C repo.git show FETCH_HEAD:tools/card/server.py > server.py
pkill -f /srv/server.py || true; sleep 1
nohup setsid python3 /srv/server.py > server.log 2>&1 < /dev/null &
sleep 1; echo "key $(cat key)"; vulkaninfo --summary 2>/dev/null | grep deviceName
