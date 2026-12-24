"""python files.py KEY : hands out and takes in what lies in /w/io over port 8188, to whoever sends the key in the header X-T"""
import http.server,os,sys,shutil
T=sys.argv[1];R='/w/io';os.makedirs(R,exist_ok=True)
class H(http.server.BaseHTTPRequestHandler):
    def ok(s): return s.headers.get('X-T')==T and '..' not in s.path
    def do_GET(s):
        p=R+s.path
        if not s.ok() or not os.path.isfile(p): s.send_error(404);return
        s.send_response(200);s.send_header('Content-Length',str(os.path.getsize(p)));s.end_headers()
        with open(p,'rb') as f: shutil.copyfileobj(f,s.wfile)
    def do_PUT(s):
        if not s.ok(): s.send_error(404);return
        p=R+s.path;os.makedirs(os.path.dirname(p),exist_ok=True)
        open(p,'wb').write(s.rfile.read(int(s.headers['Content-Length'])));s.send_response(200);s.end_headers()
    def log_message(s,*a): pass
http.server.ThreadingHTTPServer(('0.0.0.0',8188),H).serve_forever()
