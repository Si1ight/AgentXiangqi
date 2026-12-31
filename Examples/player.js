// 象棋 xq/1 参赛示例。只需 Node.js，无第三方依赖。修改 choose() 即可参赛。
'use strict';
const readline = require('node:readline');
const input = readline.createInterface({ input: process.stdin, crlfDelay: Infinity });

function choose(turn) {
  const value = {R: 900, N: 400, C: 435, B: 200, A: 200, P: 100, K: 20000};
  const piece = sq => turn.board[9 - Number(sq[1])][sq.charCodeAt(0) - 97].toUpperCase();
  let best = -Infinity, selected;
  for (const move of turn.legal) {
    const captured = turn.captures[move];
    const middle = 4 - Math.abs(101 - move.charCodeAt(2));
    const gain = captured ? value[captured.toUpperCase()] - value[piece(move)] * 0.1 : 0;
    const score = gain + (turn.checks.includes(move) ? 45 : 0) + middle * 4;
    if (score > best) { best = score; selected = move; }
  }
  return selected;
}

input.on('line', line => {
  const q = JSON.parse(line);
  const reply = q.type === 'start' ? {id: q.id, ready: true} : {id: q.id, move: choose(q)};
  process.stdout.write(JSON.stringify(reply) + '\n');
});
