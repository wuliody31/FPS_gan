#!/bin/bash
# 用法：verify_one.sh <标签>   包内整套自检 + bot 1 局，另外打印"最后一颗子弹"的自检行和 bot 日志行（verify_all.sh 的单局版）
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
reap() {
  for i in $(seq 1 10); do [ "$(tasklist 2>/dev/null | grep -ci 'FPS_gan.exe')" = "0" ] && return; sleep 3; done
  powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='FPS_gan.exe'\" | Where-Object { \$_.CommandLine -like '*-quitwhendone*' } | ForEach-Object { 'REAPED hung pid ' + \$_.ProcessId; Stop-Process -Id \$_.ProcessId -Force }"
}
rm -f Build/selftest.log
cmd //c start "" "Build\FPS_gan.exe" -selftest -quitwhendone -mute -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile "Build\selftest.log"
for i in $(seq 1 48); do sleep 10; grep -q "\[SELFTEST\] DONE" Build/selftest.log 2>/dev/null && break; done
echo "SELFTEST lines=$(grep -c '\[SELFTEST\]' Build/selftest.log) done=$(grep -c '\[SELFTEST\] DONE' Build/selftest.log) exceptions=$(grep -ciE 'exception|NullReference' Build/selftest.log)"
grep -E "\[SELFTEST\] (lastbullet|last bullet|LastBullet)" Build/selftest.log | cut -c1-300
reap
echo "--- bot"; bash "$HERE/botbuild.sh" "$1"; reap
grep -h "LASTBULLET" "Autoplay/build_$1.log" | cut -c1-200
echo VERIFY_DONE
