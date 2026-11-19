"""bot 日志体检（M2d 调参用）：

    python AgentScripts/runcheck.py Autoplay/run_xxx.log [更多日志...]

每局一段：结果、用时、掉血；压力值 P 的最大值和"连续 >= 0.8 最长多久"（SPEC §13 M2d：P 不能长期 >= 0.8）；
三态循环（peak -> relax -> build-up）有没有走完整；出了哪些遭遇卡；已察觉威胁点有没有超过硬上限 16；
倒地 / 扶起 / 流血流完；撤离段的时间线。最后一行是这几局的合计。只读日志，不碰编辑器。
"""
import io
import re
import sys

STAMP = re.compile(r'\[(\d+\.\d+)s\]')


def stamp(line):
    m = STAMP.match(line)
    return float(m.group(1)) if m else None


def check(path):
    lines = io.open(path, encoding='utf-8', errors='replace').read().splitlines()
    out = {'file': path.replace('\\', '/').split('/')[-1]}

    result = [l for l in lines if '[RESULT]' in l]
    out['result'] = result[-1].split('[RESULT]')[1].strip() if result else 'NO RESULT'
    out['end'] = stamp(result[-1]) if result else 0.0

    # Director 每 5 s 一行采样
    samples = []
    for l in lines:
        m = re.search(r'\[DIRECTOR\] t=(\d+) state=(\w+)\(\d+s\) P=([\d.]+) .*alive=(\d+)/(\d+)', l)
        if m:
            samples.append((float(m.group(1)), float(m.group(3)), int(m.group(4))))
    out['samples'] = len(samples)
    out['p_max'] = max((p for _, p, _ in samples), default=0.0)
    longest, start = 0.0, None
    for t, p, _ in samples:
        if p >= 0.8:
            start = t if start is None else start
            longest = max(longest, t - start + 5.0)
        else:
            start = None
    out['p_high_longest'] = longest
    out['p_high_samples'] = sum(1 for _, p, _ in samples if p >= 0.8)
    out['alive_max'] = max((a for _, _, a in samples), default=0)
    # 硬上限取日志里出现过的最大值（精英在场时它会临时降到三成，那时场上的敌人本来就可以比它多）
    out['cap'] = max((int(m.group(1)) for m in (re.search(r'\[DIRECTOR\] t=.*alive=\d+/(\d+)', l) for l in lines) if m), default=0)
    out['over_cap'] = sum(1 for _, _, a in samples if a > out['cap'])

    # 三态循环：出现过 Peak -> Relax，而且 Relax 之后回到了 BuildUp
    seq = [m.group(2) for m in (re.search(r'\[DIRECTOR\] (\w+) -> (\w+)', l) for l in lines) if m]
    out['cycle'] = any(seq[i] == 'Relax' and seq[i + 1] == 'BuildUp' and 'Peak' in seq[:i] for i in range(len(seq) - 1))
    out['cards'] = [m.group(1) for m in (re.search(r'\[DIRECTOR\] (?:pulse \w+: )?card (\w+) \(', l) for l in lines) if m]

    summary = next((l for l in lines if '[BOT] hp=' in l), '')
    for key in ['damageTaken', 'stimsUsed', 'downed', 'matesDowned', 'matesDied', 'revives', 'assistOrders']:
        m = re.search(r'\b' + key + r'=(-?[\d.]+)', summary)
        out[key] = m.group(1) if m else '?'
    out['revived_events'] = sum(1 for l in lines if 'revived by' in l)
    out['walked_to_revive'] = sum(1 for l in lines if '[BOT] going to revive' in l)

    woke = [stamp(l) for l in lines if '[ELITE]' in l and 'woke' in l]
    killed = [stamp(l) for l in lines if '[ELITE]' in l and 'killed' in l]
    out['elite'] = ('killed after %.0f s' % (killed[0] - woke[0])) if woke and killed else ('not killed' if woke else 'not met')

    out['exfil'] = [l[:118] for l in lines if '[EXFIL]' in l or 'DIRECTOR] pulse' in l or 'DIRECTOR] finale' in l]
    fps = sorted(float(m.group(1)) for m in (re.search(r'\[FPS\] ([\d.]+)', l) for l in lines[2:]) if m)
    out['fps_median'] = fps[len(fps) // 2] if fps else 0.0
    return out


def main(paths):
    runs = [check(p) for p in paths]
    for r in runs:
        print('== %s | %s | %.0f s' % (r['file'], r['result'][:80], r['end']))
        print('   damage=%s stims=%s downed=%s matesDowned=%s matesDied=%s | revived: %d times (by the bot: %s; bot set off to revive %d times) | assistOrders=%s | elite %s'
              % (r['damageTaken'], r['stimsUsed'], r['downed'], r['matesDowned'], r['matesDied'], r['revived_events'],
                 r['revives'], r['walked_to_revive'], r['assistOrders'], r['elite']))
        print('   P max=%.2f; samples >= 0.8: %d of %d; longest stretch >= 0.8: %.0f s | aware threat max=%d; samples over the cap of %d: %d'
              % (r['p_max'], r['p_high_samples'], r['samples'], r['p_high_longest'], r['alive_max'], r['cap'], r['over_cap']))
        print('   full cycle=%s | cards=%s | fps median=%.0f' % (r['cycle'], ','.join(r['cards']) or '-', r['fps_median']))
        for l in r['exfil']:
            print('     ' + l)
    if runs:
        kinds = sorted(set(c for r in runs for c in r['cards']))
        print('TOTAL: %d runs | wins=%d | stuck or timeout=%d | distinct cards=%d %s | runs with a full cycle=%d | longest P >= 0.8 stretch=%.0f s'
              % (len(runs), sum(1 for r in runs if r['result'].startswith('WIN')),
                 sum(1 for r in runs if r['result'].startswith(('STUCK', 'TIMEOUT'))), len(kinds), kinds,
                 sum(1 for r in runs if r['cycle']), max(r['p_high_longest'] for r in runs)))


if __name__ == '__main__':
    if len(sys.argv) < 2:
        print(__doc__)
    else:
        main(sys.argv[1:])
