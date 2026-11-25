#!/bin/bash
# 用法：selftest_only.sh   在打包后的程序里跑整套自检（720p 窗口），打印行数 / DONE / 异常数和灵敏度探针那一行；卡在退出上的进程按进程号结束
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
rm -f Build/selftest.log Build/Screenshots/selftest_sensitivity.png
cmd //c start "" "Build\FPS_gan.exe" -selftest -quitwhendone -mute -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile "Build\selftest.log"
for i in $(seq 1 48); do sleep 10; grep -q "\[SELFTEST\] DONE" Build/selftest.log 2>/dev/null && break; done
echo "SELFTEST lines=$(grep -c '\[SELFTEST\]' Build/selftest.log) done=$(grep -c '\[SELFTEST\] DONE' Build/selftest.log) exceptions=$(grep -ciE 'exception|NullReference' Build/selftest.log)"
grep -a "\[SELFTEST\] look:" Build/selftest.log | cut -c1-420
for i in $(seq 1 10); do [ "$(tasklist 2>/dev/null | grep -ci 'FPS_gan.exe')" = "0" ] && break; sleep 3; done
powershell -NoProfile -Command "Get-CimInstance Win32_Process -Filter \"Name='FPS_gan.exe'\" | Where-Object { \$_.CommandLine -like '*-quitwhendone*' } | ForEach-Object { 'REAPED hung pid ' + \$_.ProcessId; Stop-Process -Id \$_.ProcessId -Force }"
echo SELFTEST_DONE
