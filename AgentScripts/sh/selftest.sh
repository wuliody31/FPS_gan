#!/bin/bash
# 用法：selftest.sh <等待秒数> [grep 模式]   跑一遍自检，打印匹配的行 + 总行数
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
run() { unity command "script run" --file "$1" --entry "$2" ${3:+--args "$3"} > "$SCRATCH/fpsgan_sr.txt" 2>&1; grep -o '"result":"[^"]*"' "$SCRATCH/fpsgan_sr.txt" || tail -c 400 "$SCRATCH/fpsgan_sr.txt"; }
# 编辑器已经在 Play Mode（不是本脚本启动的）时拒绝执行
if run AgentScripts/DevSwitch.cs DevSwitch.Get | grep -q "playing=True"; then echo "REFUSED: editor is already in Play Mode (not started by this script)"; exit 3; fi
run AgentScripts/DevSwitch.cs DevSwitch.Set '[true, false]' > /dev/null
unity command "console clear" > /dev/null 2>&1
unity command "editor.playmode start" > /dev/null 2>&1
sleep ${1:-125}
for i in 1 2 3 4 5 6; do
  # --tail 600：默认只返回最近 100 条；加了 [DIRECTOR] 日志之后一次自检有 130 多条，不加会把前面的自检行截掉
  unity command "console get" --tail 600 > "$SCRATCH/fpsgan_cc.txt" 2>&1
  python -I "$HERE/readlog.py" "$SCRATCH/fpsgan_cc.txt" SELFTEST > "$SCRATCH/fpsgan_st.txt"
  grep -q "SELFTEST\] DONE" "$SCRATCH/fpsgan_st.txt" && break
  sleep 10
done
unity command "editor.playmode stop" > /dev/null 2>&1
sleep 3
run AgentScripts/DevSwitch.cs DevSwitch.Set '[false, false]'
echo "lines=$(grep -c SELFTEST "$SCRATCH/fpsgan_st.txt") done=$(grep -c 'SELFTEST\] DONE' "$SCRATCH/fpsgan_st.txt")"
grep -E "${2:-DONE}|^error|^warn|entries" "$SCRATCH/fpsgan_st.txt" | sed -E 's/^log \| \[SELFTEST\] //' | cut -c1-640
