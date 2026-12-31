"""象棋 xq/1 参赛示例，Python 3，仅用标准库。修改 choose() 即可参赛。"""
import json
import random
import sys


def choose(turn):
    # board 第 0 行对应棋盘 9 路。captures 的键为走法，值为被吃子。
    values = {"K": 20000, "R": 900, "N": 400, "B": 200, "A": 200, "C": 440, "P": 100}
    rng = random.Random(turn["seed"] + turn["ply"])

    def score(move):
        target = turn["captures"].get(move, "").upper()
        check = 32 if move in turn["checks"] else 0
        return values.get(target, 0) + check + rng.random()

    return max(turn["legal"], key=score)


def main():
    for line in sys.stdin.buffer:
        msg = json.loads(line)
        if msg["type"] == "start":
            reply = {"id": msg["id"], "ready": True}
        else:
            reply = {"id": msg["id"], "move": choose(msg)}
        # stdout 只给裁判使用，调试信息写 stderr。
        print(json.dumps(reply, separators=(",", ":")), flush=True)


if __name__ == "__main__":
    main()
