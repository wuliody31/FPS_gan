#!/bin/bash
# 用法：botbuild.sh <标签>   在打包后的程序里跑一局 bot（1080p 窗口），打印结果和帧率
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
rm -f Build/autoplay.log
before=$(ls Build/Autoplay/*.log 2>/dev/null | wc -l)
cmd //c start "" "Build\FPS_gan.exe" -autoplay -quitwhendone -mute -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -logFile "Build\autoplay.log"
for i in $(seq 1 19); do sleep 30; f=$(ls -t Build/Autoplay/*.log 2>/dev/null | head -1); n=$(ls Build/Autoplay/*.log 2>/dev/null | wc -l); if [ "$n" -gt "$before" ] && grep -q "\[RESULT\]" "$f"; then break; fi; done
f=$(ls -t Build/Autoplay/*.log | head -1); cp "$f" "Autoplay/build_$1.log"
grep -E "RESULT" "$f" | cut -c1-170
grep -E "\[BOT\] (hp=|kills=)" "$f" | cut -c1-230
grep "\[FPS\]" "$f" | awk 'NR>2{print $3}' | sort -n | awk '{a[NR]=$1} END{if(NR>0) print "fps: min="a[1]" p10="a[int(NR*0.1)+1]" median="a[int((NR+1)/2)]" n="NR}'
echo "exceptions=$(grep -ciE 'exception|NullReference' Build/autoplay.log) stillRunning=$(tasklist 2>/dev/null | grep -ci 'FPS_gan.exe')"
