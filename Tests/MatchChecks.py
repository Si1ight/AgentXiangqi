"""End-to-end checks of the actual Windows xq.exe, using only our own programs."""
import argparse
import concurrent.futures
import csv
import json
import os
import pathlib
import shutil
import subprocess
import sys
import tempfile
import time

Path = pathlib.Path
parser=argparse.ArgumentParser()
parser.add_argument("binary",type=Path)
parser.add_argument("--report",type=Path)
parser.add_argument("--powershell",action="store_true",help="test a local ps1 if the existing execution policy permits it")
opt=parser.parse_args()
tool=opt.binary.resolve()
fixtures=Path(__file__).resolve().parent/"Fixtures"
node=shutil.which("node")
assert node and tool.is_file()
work=Path(tempfile.mkdtemp(prefix="象棋 赛事复验 "))
env=dict(os.environ,XQ_HOME=str(work/"用户"),XQ_TEST_PRIVATE="not-for-players")
passed=[]
def ok(cond,msg):
    if not cond: raise AssertionError(msg)
    passed.append(msg)
    if len(passed)%10==0:print("PASS",len(passed),msg,flush=True)
def cmd(*tokens,code=0):
    p=subprocess.run([tool,*map(str,tokens),"--json"],text=True,encoding="utf-8",capture_output=True,cwd=work,env=env,timeout=240)
    assert p.returncode==code,(tokens,p.returncode,p.stdout[:800],p.stderr[:500])
    assert not p.stderr.strip() and len(p.stdout.splitlines())==1,p.stderr[:400]
    return json.loads(p.stdout)
def read(path):return json.loads(path.read_text(encoding="utf-8-sig"))
def put(path,obj):path.write_text(json.dumps(obj,ensure_ascii=False,indent=2),encoding="utf-8")
def player(mode="ok"):
    return {"name":"测算","program":sys.executable,"args":["-u",str(fixtures/"probe.py"),mode]}
def example(mode="ok",n=4,cpu=100,wall=5000):
    return {"title":"自动检查","single":True,"maxPly":n,"cpuMs":cpu,"wallMs":wall,"players":[player(mode),{"name":"应答","program":node,"args":[str(fixtures/"take.js")]}]}
def battle(tag,config):
    file=work/(tag+".json")
    put(file,config)
    directory=work/tag
    report=cmd("arena","run",file,"--fast","--out",directory,"--trust")
    proof=cmd("arena","verify",directory)
    ok(report["games"]==proof["games"] and report["completed"]==1,"replay "+tag)
    return read(directory/"games/00001.json")
def why(g):return g["reason"],g["arena"],[m.get("autoReason") for m in g["moves"]]

out=work/"选手 程序"
ok(len(cmd("arena","init",out)["files"])>=4,"embedded examples")
ok(cmd("arena","init",out,code=2)["error"]=="exists","init never overwrites")
ok(not (work/"用户").exists(),"arena does not create an ordinary room")
ok(len(cmd("position")["legal"])==44,"opening")
ok(len(cmd("position","h2e2")["legal"])>0,"stateless simulation")
ok(cmd("arena","check",out/"双脚本.json")["total"]==2,"validate both colours")
ok(cmd("arena","run",out/"双脚本.json",code=2)["error"]=="trust_required","no implicit programs")
ok(cmd("duel",out/"player.py",out/"player.js",code=2)["error"]=="trust_required","no implicit duel")
ok(cmd("duel","greedy","search","--cpu-ms",0,code=2)["error"]=="arguments","invalid CPU")
ok(cmd("duel","greedy","search","--demo","--fast",code=2)["error"]=="arguments","exclusive modes")
q=example("ok")
q["players"][1]["name"]=q["players"][0]["name"]
put(work/"bad.json",q)
ok(cmd("arena","check","bad.json",code=2)["error"]=="bad_contest","reject duplicate player")
q=example()
q["typo"]=7
put(work/"bad.json",q)
ok(cmd("arena","check","bad.json",code=2)["error"]=="bad_contest","reject misspelled settings")
# CLI and player protocol check. Regression for Unicode paths and arguments.
duel=cmd("duel",out/"player.py",out/"player.js","--trust","--cpu-ms",100,"--max-ply",18,"--fast","--swap")
ok(duel["total"]==2 and all(x["played"]==2 and x["faults"]==0 for x in duel["standings"]),"Python vs Node two legs")
ok(all(g["redAuto"]==g["blackAuto"]==0 for g in duel["games"]),"no false timeouts across languages")
ok(duel["games"][0]["red"]==duel["games"][1]["black"] and duel["games"][0]["black"]==duel["games"][1]["red"],"colour swap")
ok(cmd("arena","verify",duel["folder"])["ev"]=="verified","cross-language results")
if opt.powershell:
    # Compatibility only. Tiered JIT activity after ready also consumes the budget.
    # The deliberate CPU violations below still run with a 40 ms cap.
    powershell=cmd("duel",fixtures/"take.ps1",out/"player.py","--trust","--cpu-ms",3000,"--startup-ms",45000,"--max-ply",6,"--fast")
    ok(powershell["games"][0]["ply"]==6 and all(x["faults"]==x["substitutions"]==0 for x in powershell["standings"]),"PowerShell vs Python")
    ok(cmd("arena","verify",powershell["folder"])["ev"]=="verified","PowerShell replay")
for mode in ("busy","child"):
    g=battle(mode,example(mode,2,40))
    ok(g["moves"][0]["autoReason"]=="cpu_timeout" and g["arena"]["cpuTicks"][0]>400000,"CPU limit including job "+mode)
    ok(g["moves"][0]["ucci"] in cmd("position")["legal"] and g["moves"][1]["side"]=="black","legal substitute "+mode)
q=example("ponder",3,40)
q["players"][1]={**player("delay"),"name":"候手"}
g=battle("ponder",q)
ok(g["moves"][2]["autoReason"]=="cpu_timeout","background thinking is charged on next turn")
g=battle("first",example("first",4,40))
ok([m["autoReason"] for m in g["moves"]]==["cpu_timeout",None,None,None],"new runner after timeout and no late reply")
g=battle("sleep",example("sleep",2,100,5000))
ok(g["arena"]["elapsedMs"][0]>=150 and g["moves"][0]["autoReason"] is None,"waiting is not CPU")
g=battle("stall",example("stall",1,200,320))
ok(g["moves"][0]["autoReason"]=="wall_timeout","hung peer gets legal move")
# Start in check: only two legal king evasions.
q=example("ok",2,40)
q["players"][0]=player("busy")
q["players"].reverse()
q["openings"]=["4k4/9/9/9/9/4R4/9/9/9/4K4 b - - 0 1"]
g=battle("应将",q)
ok(g["moves"][0]["ucci"] in ("e9d9","e9f9") and g["moves"][0]["autoReason"]=="cpu_timeout","only legal check evasions")
ok(g["moves"][1]["side"]=="red" and not any(m["ucci"]=="pass" for m in g["moves"]),"no pass and no capture of general")
loaded=cmd("load",work/"应将/games/00001.json","--room","watch")
ok(loaded["fen"]==g["moves"][-1]["fen"] and loaded["reason"]=="move_limit","replay in ordinary client with adjudicated draw")
ok(cmd("arena","replay",work/"应将","--game",1,"--ply",1)["last"]["ucci"]==g["moves"][0]["ucci"],"inspect intermediate position")
for mode,reason in (("illegal","invalid_move"),("pass","invalid_move"),("exit","no_response"),("resign","resign"),("stale","wrong_id"),("badready","bad_output"),("malformed","bad_output"),("flood","bad_output"),("env","move_limit"),("stderr","move_limit")):
    g=battle(mode,example(mode,2))
    ok(g["reason"]==reason and (reason=="move_limit" or g["result"]=="black"),mode+" verdict")
q=example("badready")
q["players"][1]={**player("badready"),"name":"乙"}
g=battle("double",q)
ok(g["reason"]=="double_fault" and all(x["points"]==0 for x in read(work/"double/results.json")["standings"]),"two failures do not earn points")
# Pause and resume, detached observation, tournament files.
directory=work/"三人"
cfg=out/"赛制.json"
base=["arena","run",cfg,"--out",directory,"--max-ply","12"]
s=cmd(*base,"--games",2)
ok(s["ev"]=="paused" and s["completed"]==2,"pause")
ok(cmd("arena","verify",directory)["ev"]=="verified","paused checkpoint")
orig=read(directory/"games/00001.json")
ok(cmd(*base,code=2)["error"]=="exists","protect nonempty output")
ok(cmd(*base,"--resume","--seed",327,code=2)["error"]=="changed","resume rejects changed config")
s=cmd(*base,"--resume")
ok(s["completed"]==6 and read(directory/"games/00001.json")==orig,"resume without duplicate")
ok(cmd("arena","status",directory)["state"]=="finished","status")
ok(all(x["asRed"]==x["asBlack"]==2 and x["played"]==4 for x in s["standings"]),"balance and byes")
ok(cmd("arena","verify",directory)["completed"]==6,"unmodified six games verifiable")
with (directory/"standings.csv").open(encoding="utf-8-sig",newline="") as stream:
    rows=list(csv.reader(stream))
ok(len(rows)==4 and all(len(row)==len(rows[0]) for row in rows),"valid CSV")
g=read(work/"应将/games/00001.json")
g["moves"][0]["drawSample"] ^= 1
put(work/"应将/games/00001.json",g)
ok(cmd("arena","verify",work/"应将",code=2)["error"] in ("bad_record","verification_failed"),"corrupt sample rejected")
s=read(directory/"results.json")
s["standings"][0]["points"]+=1
put(directory/"results.json",s)
ok(cmd("arena","verify",directory,code=2)["error"]=="verification_failed","tampered standings rejected")
# Use one entrant directly in the ordinary Agent seat.
q=cmd("new","--agent","black","--room","seat")
ok(q["turn"]=="red","fresh human turn")
q=cmd("new","--agent","both","--room","seat","--at",q["at"])
q=cmd("play","h2e2","--at",q["at"],"--room","seat","--side","red")
q=cmd("drive",out/"双脚本.json","--player","飞炮","--room","seat","--side","black","--trust","--once","--at",q["at"])
ok(q["played"]==1 and q["turn"]=="red" and q["ply"]==2,"external script ordinary room")
# The same timeout rule applies to a script in a normal invited seat.
put(work/"invited.json",example("busy",2,40))
seat=cmd("new","--agent","red","--room","invited")
position=cmd("position")
driven=cmd("drive",work/"invited.json","--room","invited","--side","red","--player","测算","--trust","--once","--at",seat["at"])
ok(driven["played"]==1 and driven["turn"]=="black" and driven["last"]["autoReason"]=="cpu_timeout" and driven["last"]["ucci"] in position["legal"],"legal substitution in ordinary script seat")
ok(cmd("see","--room","invited","--side","red")["fen"]==driven["fen"],"ordinary room retained the substituted move")
ok(cmd("arena","stop",directory,code=2)["error"]=="idle","stop idle rejected")
# Stop a real external CLI process cleanly while it is waiting for a script.
d=work/"stop"
q=example("stall",8,200,30000);put(work/"stop.json",q)
with concurrent.futures.ThreadPoolExecutor() as pool:
    future=pool.submit(cmd,"arena","run","stop.json","--out",d,"--trust")
    end=time.monotonic()+60
    while not (d/"status.json").exists() and time.monotonic()<end:time.sleep(.1)
    status=cmd("arena","status",d)
    ok(status["state"]=="running","live status")
    ok(cmd("arena","run","stop.json","--out",d,"--trust","--resume",code=2)["error"]=="busy","exclusive referee")
    ok(cmd("arena","stop",d)["ev"]=="stop_requested","stop signalled")
    ok(future.result(timeout=45)["ev"]=="paused","active stop does not award loss")
    ok(cmd("arena","verify",d)["completed"]==0,"stopped game not counted")
report={"result":"PASS","count":len(passed),"passed":passed,"protocol":"xq/1"}
if opt.report:put(opt.report,report)
print("PASS",len(passed),"artifacts",work)
