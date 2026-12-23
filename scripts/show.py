import json,sys
for r in json.load(open(sys.argv[1])): print(r['name'],r['kept'],round(r['err_mean'],3),round(r['err_99'],3),r['worst']);print('  ',[c for c in r['clips'] if c[3] or (c[6] and c[5]>.08)])
