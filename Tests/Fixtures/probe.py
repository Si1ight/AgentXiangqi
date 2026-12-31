"""Synthetic local opponents for the two-program integration suite, not distributed in the game."""
import json
import os
import subprocess
import sys
import time

mode = sys.argv[1] if len(sys.argv) > 1 else "busy"
def burn(t):
    start = time.process_time()
    while time.process_time() - start < t:
        sum(range(800))

for line in sys.stdin:
    q = json.loads(line)
    answer = {"id":q["id"]}
    if q["type"] == "start":
        if mode == "startup":
            time.sleep(1)
        if mode == "badready":
            print('not a reply', flush=True)
            break
        if mode == "env":
            assert not os.getenv("XQ_TEST_PRIVATE")
        answer["ready"] = True
    else:
        if mode=="busy" or (mode=="first" and q["ply"]==0):
            burn(0.38)
        if mode=="child":
            subprocess.run([sys.executable, "-c", "import time\ns=time.process_time()\nwhile time.process_time()-s < .5: sum(range(1000))"])
        if mode=="sleep": time.sleep(.18)
        if mode=="delay": time.sleep(1.5)
        if mode=="stall": time.sleep(15)
        if mode=="exit": sys.exit(0)
        if mode=="malformed":
            print('unstructured log', flush=True)
            break
        if mode=="flood":
            print("x"*20000,flush=True)
            break
        if mode=="stderr":
            sys.stderr.write('message'*5000)
            sys.stderr.flush()
        if mode=="stale":
            answer['id']='wrong'
        if mode=="first" and q["ply"]==2:
            assert q["history"][0]!="pass" and q["substitutions"][0]["reason"]=="cpu_timeout"
        move = "resign" if mode=="resign" else "a0a0" if mode=="illegal" else "pass" if mode=="pass" else q["legal"][0]
        answer["move"] = move
    print(json.dumps(answer), flush=True)
    if mode=="ponder" and q["type"]=="turn" and q["ply"]==0: burn(.75)
