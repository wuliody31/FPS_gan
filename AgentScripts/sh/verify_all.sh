#!/bin/bash
# 用法：verify_all.sh <标签>   包内整套自检 + bot 3 局（日志存成 Autoplay/build_<标签>_1..3.log），顺序跑；每一步之后确认自己起的进程退了（卡在退出上的按进程号结束）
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
grep -E "\[SELFTEST\] bodies" Build/selftest.log | cut -c1-1200
reap
for k in 1 2 3; do echo "--- bot $k"; bash "$HERE/botbuild.sh" "$1_$k"; reap; done
python -I AgentScripts/runcheck.py Autoplay/build_$1_1.log Autoplay/build_$1_2.log Autoplay/build_$1_3.log 2>&1 | grep -a -E "P max|fps median|TOTAL" | cut -c1-230
echo VERIFY_DONE
