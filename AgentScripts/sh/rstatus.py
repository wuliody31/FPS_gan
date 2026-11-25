# 用法：rstatus.py <script recompile_status 的输出文件>   打印编译状态和头 45 条错误
import io,json,sys
s=io.open(sys.argv[1],encoding='utf-8',errors='replace').read()
i=s.find('{'); j=s.rfind('}')
try:
    d=json.loads(s[i:j+1])
    errs=d.get('errors',[])
    print('status',d.get('status'),'failed',d.get('failed'),'errors',len(errs))
    for e in errs[:45]: print(' ',e[:240])
except Exception as ex:
    print('parse fail',ex); print(s[:600])
