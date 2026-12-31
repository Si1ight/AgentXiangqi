const readline = require("node:readline");
readline.createInterface({input: process.stdin, crlfDelay:Infinity}).on("line", line=>{
  const q=JSON.parse(line);
  if (q.type==="turn" && Object.values(q.captures).some(p=>p.toUpperCase()==="K")) throw Error("illegally exposed king");
  const reply=q.type==="start"?{id:q.id,ready:true}:{move:q.legal[0],id:q.id};
  console.log(JSON.stringify(reply));
});
