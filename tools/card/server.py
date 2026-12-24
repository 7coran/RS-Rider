#!/usr/bin/env python3
"""Draws pictures and test rides on a machine with a real graphics card, for whoever has the key. setup.sh starts it, draw.sh asks it.

A job is a git bundle of somebody's tree (what GitHub already has is left out) and the words for Rider. It is put into one of a few
working copies, built there (only what changed since that copy's last job) and run; what it wrote is fetched as one tar file."""
import hmac, http.server, json, os, re, shutil, subprocess, tarfile, threading, time, uuid

ROOT, LEVEL = "/srv", "/srv/level"
KEY = open("/srv/key").read().strip()
COPIES, AT_ONCE, LONGEST, KEPT = 5, 2, 900, 3 * 3600       # working copies; programs on the card together; seconds a run may take; seconds results stay
MOST = 90 << 20                                             # bytes of a request: what the way here lets through

jobs, lock, card, repo = {}, threading.Condition(), threading.Semaphore(AT_ONCE), threading.Lock()
copies = [{"dir": f"{ROOT}/copies/{i}", "who": None, "used": 0, "busy": False} for i in range(COPIES)]


def run(job, words, seconds, **more):
    with open(job["log"], "ab") as log:
        p = subprocess.Popen(words, stdout=log, stderr=subprocess.STDOUT, stdin=subprocess.DEVNULL, start_new_session=True, **more)
        try:
            return p.wait(seconds)
        except subprocess.TimeoutExpired:
            os.killpg(p.pid, 9); p.wait(); log.write(f"\nStopped after {seconds} s\n".encode()); return 124


def git(job, *words, dir=f"{ROOT}/repo.git"):
    if run(job, ["git", "-C", dir, *words], 300):
        raise RuntimeError("git " + words[0] + " failed")


def take(who):
    """The copy this person had last, else the one unused for longest."""
    with lock:
        while not (free := [c for c in copies if not c["busy"]]):
            lock.wait()
        c = min(free, key=lambda c: (c["who"] != who, c["used"])); c.update(busy=True, who=who)
        return c


def work(job):
    copy = None
    try:
        copy = take(job["who"]); job["state"] = "building"; began = time.time()
        ref = f"refs/jobs/{job['id']}"
        with repo:
            git(job, "fetch", "-q", "--prune", "origin", "+refs/heads/*:refs/remotes/origin/*", "^refs/heads/level", "+refs/pull/*/head:refs/remotes/pull/*")
            if job["bundle"]:
                git(job, "fetch", "-q", job["bundle"], f"+refs/card/tree:{ref}")
            else:
                git(job, "update-ref", ref, job["commit"])
            if not os.path.isdir(copy["dir"]):
                git(job, "worktree", "add", "-q", "--detach", copy["dir"], ref)
        git(job, "checkout", "-q", "--force", "--detach", ref, dir=copy["dir"])
        git(job, "clean", "-fdq", "-e", "bin", "-e", "obj", "-e", "built", dir=copy["dir"])
        built = copy["dir"] + "/built"
        if run(job, ["dotnet", "build", "Rider.csproj", "-c", "Release", "-o", built, "-v", "q", "-nodeReuse:false", "-clp:ErrorsOnly"], 600, cwd=copy["dir"]):
            raise RuntimeError("it does not build")
        job["built"] = round(time.time() - began); job["state"] = "waiting for the card"
        words = [w.replace("OUT", job["out"], 1) if re.match(r"OUT($|[/.])", w) else w for w in job["words"]]
        if "-level" not in words and "-grey" not in words:
            words += ["-level", LEVEL]
        with card:
            job["state"] = "drawing"; began = time.time()
            code = run(job, [built + "/Rider", *words], job["seconds"], cwd=job["out"], env={**os.environ, "XDG_DATA_HOME": job["dir"] + "/home"})
            job["ran"] = round(time.time() - began)
        with tarfile.open(job["dir"] + "/out.tar", "w") as t:
            t.add(job["out"], ".")
        job["code"] = code
    except Exception as e:
        job["code"] = 1
        with open(job["log"], "ab") as log:
            log.write(f"\n{e}\n".encode())
    finally:
        if copy:
            with lock:
                copy.update(busy=False, used=time.time()); lock.notify_all()
        shutil.rmtree(job["out"], ignore_errors=True)
        job["ended"] = time.time(); job["state"] = "done"


def sweep():
    while True:
        time.sleep(300)
        for i, j in list(jobs.items()):
            if j["state"] == "done" and time.time() - j["ended"] > KEPT:
                shutil.rmtree(j["dir"], ignore_errors=True); del jobs[i]


class Door(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def say(self, code, what):
        b = json.dumps(what).encode(); self.send_response(code); self.send_header("Content-Type", "application/json"); self.send_header("Content-Length", str(len(b))); self.end_headers(); self.wfile.write(b)

    def known(self):
        if hmac.compare_digest(self.headers.get("X-Key", ""), KEY):
            return True
        self.close_connection = True; self.say(403, {"error": "wrong key"}); return False

    def do_POST(self):
        if not self.known():
            return
        size = int(self.headers.get("Content-Length", 0))
        if size > MOST:
            self.close_connection = True; return self.say(413, {"error": "too large: push the branch first, then only the rest is sent"})
        ask = json.loads(self.headers["X-Job"]); i = uuid.uuid4().hex[:12]; dir = f"{ROOT}/jobs/{i}"; os.makedirs(dir + "/out")
        bundle = None
        if size:
            bundle = dir + "/tree.bundle"
            with open(bundle, "wb") as f:
                while size > 0 and (part := self.rfile.read(min(size, 1 << 20))):
                    f.write(part); size -= len(part)
        if not bundle and not re.fullmatch(r"[0-9a-f]{40}", ask.get("commit", "")):
            return self.say(400, {"error": "neither a tree nor a commit"})
        jobs[i] = job = {"id": i, "who": str(ask.get("who", ""))[:60], "words": [str(w) for w in ask["words"]], "commit": ask.get("commit"), "seconds": min(int(ask.get("seconds", 600)), LONGEST),
                         "dir": dir, "out": dir + "/out", "log": dir + "/log", "bundle": bundle, "state": "waiting for a place", "asked": time.time()}
        open(job["log"], "w").close(); threading.Thread(target=work, args=[job], daemon=True).start(); self.say(200, {"id": i})

    def do_GET(self):
        if not self.known():
            return
        parts = self.path.strip("/").split("/")
        if parts == ["jobs"]:
            return self.say(200, [{k: j.get(k) for k in ("id", "who", "words", "state", "built", "ran", "code")} for j in jobs.values()])
        if len(parts) < 2 or parts[0] != "job" or parts[1] not in jobs:
            return self.say(404, {"error": "no such job"})
        job = jobs[parts[1]]
        if len(parts) == 2:
            with open(job["log"], "rb") as f:
                f.seek(0, 2); f.seek(max(0, f.tell() - 60000)); log = f.read().decode(errors="replace")
            return self.say(200, {"state": job["state"], "built": job.get("built"), "ran": job.get("ran"), "code": job.get("code"), "log": log})
        try:
            f = open(job["dir"] + "/out.tar", "rb")
        except FileNotFoundError:
            return self.say(404, {"error": "nothing was written"})
        with f:
            self.send_response(200); self.send_header("Content-Length", str(os.fstat(f.fileno()).st_size)); self.end_headers(); shutil.copyfileobj(f, self.wfile, 1 << 20)

    def log_message(self, *a):
        pass


os.makedirs(ROOT + "/jobs", exist_ok=True); os.makedirs(ROOT + "/copies", exist_ok=True)
threading.Thread(target=sweep, daemon=True).start()
http.server.ThreadingHTTPServer(("0.0.0.0", 8188), Door).serve_forever()
