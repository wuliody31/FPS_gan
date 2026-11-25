#!/bin/bash
# 用法：botline.sh [最长等待秒数]   编辑器里跑一局 bot，打印摘要（比 botsum.sh 旧，留着对照）
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
out=$(bash "$HERE/botrun.sh" ${1:-260})
echo "$out" | grep -E "^== "
echo "$out" | grep -E "CHECKPOINT" | sed -E 's/^\[([0-9.]+)s\].*cut relay ([A-C]) \| hp=([0-9]+).*/\2@\1s hp=\3/' | tr '\n' ';'; echo
echo "$out" | grep -E "held|cancelled|redeployed|stim at" | sed -E 's/^(\[[0-9.]+s\]) \[[A-Z]+\] /\1 /' | tr '\n' ';'; echo
echo "$out" | grep -E "\[BOT\] (hp=|dogsKilled)|RESULT|fps \(after" | awk '!seen[$0]++'
echo "$out" | grep -E "SQUAD\]" | tail -1
echo "$out" | grep -E "^(error|warn) \|" | head -5
