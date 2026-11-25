#!/bin/bash
# 用法：botsum.sh [最长等待秒数]   编辑器里跑一局 bot，只打印摘要行。[DIRECTOR] 的每 5 s 采样行不打印（太多），只打印状态切换 / 发卡 / 散兵的统计
HERE="$(cd "$(dirname "$0")" && pwd)"; cd "$HERE/../.."   # 项目根目录（脚本在 AgentScripts/sh/ 下）
SCRATCH="${TMPDIR:-/tmp}"                                  # 草稿文件放系统的临时目录
out=$(bash "$HERE/botrun.sh" ${1:-260})
echo "$out" | grep -E "^== |\[BOT\] driving|PHASE\] Relay|CHECKPOINT|\[BOT] (flashlight|blink|order|going|hp=|kills=|director|elite=|stim|EMP)|\[ELITE\] .*(woke|enraged|killed|retreating)|RESULT|\[EXFIL\]|\[DIRECTOR\] .*(->|card |finale|defense mode|skipped)|fps \(after" | grep -v "objective" | awk '!seen[$0]++' | cut -c1-330
echo "$out" | grep -E "SQUAD].*(state|down|redeployed|revived|bled)|BOT] (downed|revived)" | tail -12 | cut -c1-200
echo "trickle lines: $(echo "$out" | grep -c 'DIRECTOR\] trickle')  no-card lines: $(echo "$out" | grep -c 'no card fits')  ignored triggers: $(echo "$out" | grep -c 'ignored')"
echo "$out" | grep -E "^(error|warn) \|" | head -5 | cut -c1-400
echo "$out" | grep -E "^(REFUSED|switches:)"
