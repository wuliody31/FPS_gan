#!/bin/bash
# 用法：botrun.sh <最长等待秒数> [截图前缀]
# 自己开 / 关 bot 开关：跑完开关一定是关的，不会留给手动试玩的人。
# 编辑器已经在 Play Mode（不是本脚本启动的）时拒绝执行。
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
MAX=${1:-300}; SHOT=$2
sw() { unity command "script run" --file AgentScripts/DevSwitch.cs --entry "DevSwitch.$1" ${2:+--args "$2"} 2>&1 | grep -o '"result":"[^"]*"'; }
if sw Get | grep -q "playing=True"; then echo "REFUSED: editor is already in Play Mode (not started by this script)"; exit 3; fi
sw Set '[false, true]' > /dev/null
unity command "console clear" > /dev/null 2>&1
before=$(ls -t Autoplay/*.log 2>/dev/null | head -1)
unity command "editor.playmode start" > /dev/null 2>&1
sleep 6
f=$(ls -t Autoplay/*.log | head -1)
if [ "$f" = "$before" ]; then sleep 5; f=$(ls -t Autoplay/*.log | head -1); fi
waited=6; n=0
while [ $waited -lt $MAX ]; do
  if grep -q "\[RESULT\]" "$f" 2>/dev/null; then break; fi
  if [ -n "$SHOT" ] && [ $n -lt 5 ]; then
    unity command "capture game_view" --output-path "Screenshots/${SHOT}_$n.png" > /dev/null 2>&1; n=$((n+1))
  fi
  sleep 12; waited=$((waited+12))
done
sleep 6
echo "== $f (waited ${waited}s)"
grep -v "\[FPS\]\|AutoPlayBot\] log" "$f"
echo "--- fps (after warm-up): $(grep "\[FPS\]" "$f" | awk 'NR>2{print $3}' | sort -n | awk '{a[NR]=$1} END{if(NR>0) print "min="a[1]" median="a[int((NR+1)/2)]" max="a[NR]" n="NR}')"
unity command "console get" --tail 600 > "$SCRATCH/fpsgan_cc.txt" 2>&1
python -I "$HERE/readlog.py" "$SCRATCH/fpsgan_cc.txt" "zzzz" | tail -6
unity command "editor.playmode stop" > /dev/null 2>&1
sleep 4
echo "switches: $(sw Set '[false, false]')"
