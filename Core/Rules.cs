using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Xiangqi;

public sealed class GameError : Exception
{
    public readonly string Code;
    public GameError(string code, string message) : base(message) { Code = code; }
}

public readonly struct Move : IEquatable<Move>
{
    public readonly int From, To;
    public Move(int from, int to) { From = from; To = to; }
    public override string ToString() => Board.Sq(From) + Board.Sq(To);
    public bool Equals(Move m) => m.From == From && m.To == To;
    public override bool Equals(object obj) => obj is Move m && Equals(m);
    public override int GetHashCode() => From * 90 + To;
    public static Move Parse(string s)
    {
        if (s == null || s.Length != 4) throw new GameError("bad_move", "坐标示例 h2e2。");
        return new Move(Board.Index(s.Substring(0, 2)), Board.Index(s.Substring(2)));
    }
}

// Squares a0..i0 (Red home) through a9..i9 (Black home). Red is uppercase.
public sealed class Board
{
    public const string Initial = "rnbakabnr/9/1c5c1/p1p1p1p1p/9/9/P1P1P1P1P/1C5C1/9/RNBAKABNR w - - 0 1";
    public const string Pieces = "RNBAKCP";
    public readonly char[] Cells = new char[90];
    public bool Red;
    public int Quiet, Round;
    public string Side => Red ? "red" : "black";
    public static bool IsRed(char p) => p >= 'A' && p <= 'Z';
    public static char Type(char p) => char.ToUpperInvariant(p);
    public static string Sq(int i) => "" + (char)('a'+i%9) + (char)('0'+i/9);
    public static int Index(string s)
    {
        s = (s ?? "").ToLowerInvariant();
        if (s.Length != 2 || s[0] < 'a' || s[0] > 'i' || s[1] < '0' || s[1] > '9')
            throw new GameError("bad_square", "交叉点应在 a0 到 i9 之间，红方左下角为 a0。");
        return (s[0]-'a') + 9*(s[1]-'0');
    }

    public static string Han(char p, bool display = false)
    {
        int i = Pieces.IndexOf(Type(p));
        if (i < 0) return "";
        string table = IsRed(p) ? (display ? "俥傌相仕帥炮兵" : "车马相仕帅炮兵")
                                : (display ? "車馬象士將砲卒" : "车马象士将炮卒");
        return table[i].ToString();
    }

    public static Board Read(string fen, bool validate = true)
    {
        var a = (fen ?? "").Split(new[]{' ', '\t'}, StringSplitOptions.RemoveEmptyEntries);
        var b = new Board { Red = true, Round = 1 };
        if (a.Length == 0 || a.Length > 6) throw BadFen("请给出棋子位置与行棋方。");
        var rows = a[0].Replace('H','N').Replace('h','n').Replace('E','B').Replace('e','b').Split('/');
        if (rows.Length != 10) throw BadFen("棋盘需要 10 行。");
        for (int y=9; y>=0; --y)
        {
            int x=0;
            foreach (char c in rows[9-y])
            {
                if (c>='1' && c<='9') x += c-'0';
                else if (("rnbakcp"+Pieces).IndexOf(c) >= 0 && x<9) b.Cells[y*9+x++] = c;
                else throw BadFen("棋子或列数有误。");
            }
            if (x != 9) throw BadFen("每行需要 9 列。");
        }
        if (a.Length > 1)
        {
            if (a[1] == "b") b.Red = false;
            else if (a[1] != "w" && a[1] != "r") throw BadFen("行棋方应为 w 或 b。");
        }
        if ((a.Length>2 && a[2]!="-") || (a.Length>3 && a[3]!="-") ||
            (a.Length>4 && (!int.TryParse(a[4], out b.Quiet) || b.Quiet<0 || b.Quiet>100000)) ||
            (a.Length>5 && (!int.TryParse(a[5], out b.Round) || b.Round<1 || b.Round>1000000)))
            throw BadFen("回合数或计数器有误。");
        if (validate) b.Validate();
        return b;
    }

    static GameError BadFen(string why) => new GameError("bad_fen","FEN 无效，"+why);
    void Validate()
    {
        foreach (bool red in new[]{true,false})
        {
            string letters = red ? Pieces : Pieces.ToLowerInvariant();
            for (int i=0; i<7; ++i)
            {
                int n=Cells.Count(p=>p==letters[i]);
                if (n>"2222125"[i]-'0' || (i==4 && n!=1)) throw BadFen("请检查双方将帅与棋子数量。");
            }
            int pawns=0;
            for (int i=0; i<90; i++)
            {
                char p=Cells[i];
                if (p==0 || IsRed(p)!=red) continue;
                int x=i%9, y=red?i/9:9-i/9;
                bool ok=true;
                switch (Type(p))
                {
                    case 'K': ok=x>=3 && x<=5 && y<=2; break;
                    case 'A': ok=y==1 ? x==4 : (y==0||y==2) && (x==3||x==5); break;
                    case 'B': ok=y==2 ? (x==0||x==4||x==8) : (y==0||y==4) && (x==2||x==6); break;
                    case 'P':
                        ok=y>=5 || (y>=3 && x%2==0 && (pawns & (1<<x))==0);
                        if (y<5) pawns |= 1<<x;
                        break;
                }
                if (!ok) throw BadFen(Sq(i)+" 的"+Han(p)+"不可能在此处。");
            }
        }
        if (Check(!Red)) throw BadFen("非行棋方正被将军或将帅照面。");
    }

    public string Key()
    {
        var s=new StringBuilder(85);
        for (int y=9; y>=0; y--)
        {
            int empty=0;
            for (int x=0; x<9; x++)
            {
                char p=Cells[9*y+x];
                if (p==0) { empty++; continue; }
                if (empty>0) s.Append(empty);
                empty=0; s.Append(p);
            }
            if (empty>0) s.Append(empty);
            if (y>0) s.Append('/');
        }
        return s.Append(Red?" w":" b").ToString();
    }
    public string Fen => Key()+" - - "+Quiet+" "+Round;

    static readonly int[] DX = { 1, -1, 0, 0, 1, 1,-1,-1 };
    static readonly int[] DY = { 0, 0, 1,-1, 1,-1, 1,-1 };
    static readonly int[] HX = { 2, 2,-2,-2, 1,-1, 1,-1 };
    static readonly int[] HY = { 1,-1, 1,-1, 2, 2,-2,-2 };
    static bool On(int x,int y) => (uint)x<9 && (uint)y<10;

    // Inspect attacks outwards from a general. Captures by cannon require one screen.
    public bool Check(bool red)
    {
        int king=Array.IndexOf(Cells,red?'K':'k');
        if (king<0) return true;
        int x=king%9, y=king/9;
        for (int j=0;j<4;j++)
        {
            bool screen=false;
            int tx=x+DX[j], ty=y+DY[j];
            for (int step=1;On(tx,ty);step++,tx+=DX[j],ty+=DY[j])
            {
                char p=Cells[ty*9+tx];
                if (p==0) continue;
                if (IsRed(p)!=red)
                {
                    char t=Type(p);
                    if (screen) { if (t=='C') return true; }
                    else if (t=='R' || (t=='K' && tx==x) ||
                        (t=='P' && step==1 && (ty==y || ty==y+(red?1:-1)))) return true;
                }
                if (screen) break;
                screen=true;
            }
        }
        for (int j=0;j<8;j++)
        {
            int tx=x+HX[j], ty=y+HY[j];
            if (On(tx,ty) && Cells[ty*9+tx]==(red?'n':'N') &&
                Cells[(ty-HY[j]/2)*9+tx-HX[j]/2]==0) return true;
        }
        // A legal advisor or elephant cannot enter the opposing palace.
        return false;
    }

    public List<Move> Legal()
    {
        var list=new List<Move>(48);
        for (int i=0;i<90;i++)
        {
            char p=Cells[i];
            if (p==0 || IsRed(p)!=Red) continue;
            int x=i%9, y=i/9;
            char t=Type(p);
            switch(t)
            {
                case 'R': case 'C':
                    for (int d=0;d<4;d++)
                    {
                        bool screen=false;
                        for (int tx=x+DX[d],ty=y+DY[d];On(tx,ty);tx+=DX[d],ty+=DY[d])
                        {
                            int to=ty*9+tx;
                            if (Cells[to]==0)
                            {
                                if (!screen) Add(list,i,to);
                            }
                            else if (t=='C' && !screen) screen=true;
                            else { Add(list,i,to); break; }
                        }
                    }
                    break;
                case 'N':
                    for (int d=0;d<8;d++)
                    {
                        int tx=x+HX[d], ty=y+HY[d];
                        if (On(tx,ty) && Cells[(y+HY[d]/2)*9+x+HX[d]/2]==0) Add(list,i,ty*9+tx);
                    }
                    break;
                case 'B':
                    for (int d=4;d<8;d++)
                    {
                        int tx=x+2*DX[d],ty=y+2*DY[d];
                        if (On(tx,ty) && (Red?ty<=4:ty>=5) && Cells[(y+DY[d])*9+x+DX[d]]==0)
                            Add(list,i,ty*9+tx);
                    }
                    break;
                case 'K': case 'A':
                    for (int d=t=='K'?0:4;d<(t=='K'?4:8);d++)
                    {
                        int tx=x+DX[d], ty=y+DY[d];
                        if (tx>=3 && tx<=5 && (Red?ty>=0&&ty<=2:ty>=7&&ty<=9)) Add(list,i,ty*9+tx);
                    }
                    break;
                case 'P':
                    int yy=y+(Red?1:-1);
                    if (On(x,yy)) Add(list,i,yy*9+x);
                    if (Red?y>=5:y<=4)
                    {
                        if (x>0) Add(list,i,i-1);
                        if (x<8) Add(list,i,i+1);
                    }
                    break;
            }
        }
        return list;
    }
    void Add(List<Move> list,int from,int to)
    {
        char q=Cells[to];
        if (q!=0 && (IsRed(q)==Red || Type(q)=='K')) return;
        Cells[to]=Cells[from]; Cells[from]=(char)0;
        if (!Check(Red)) list.Add(new Move(from,to));
        Cells[from]=Cells[to]; Cells[to]=q;
    }
    public char Make(Move m)
    {
        char q=Cells[m.To];
        Cells[m.To]=Cells[m.From]; Cells[m.From]=(char)0;
        Quiet=q==0?Quiet+1:0;
        if (!Red) Round++;
        Red=!Red;
        return q;
    }
    public bool GivesCheck(Move m)
    {
        char q=Cells[m.To];
        Cells[m.To]=Cells[m.From]; Cells[m.From]=(char)0;
        bool check=Check(!Red);
        Cells[m.From]=Cells[m.To]; Cells[m.To]=q;
        return check;
    }

    string Number(int n) => Red ? "〇一二三四五六七八九"[n].ToString() : n.ToString();
    string FileNo(int x) => Number(Red ? 9-x : x+1);
    public string Notation(Move m)
    {
        char p=Cells[m.From], t=Type(p);
        int x=m.From%9, nx=m.To%9, dy=(m.To/9 - m.From/9)*(Red?1:-1);
        string head=Han(p)+FileNo(x);
        if (t=='R'||t=='C'||t=='N'||t=='P')
        {
            var same=new List<int>();
            for (int i=x;i<90;i+=9) if (Cells[i]==p) same.Add(i);
            if (same.Count>1)
            {
                if (Red) same.Reverse();
                int k=same.IndexOf(m.From);
                string prefix=k==0?"前":k==same.Count-1?"后":same.Count==3?"中":Number(k+1);
                bool stacks=t=='P' && Enumerable.Range(0,9).Any(f => f!=x &&
                    Enumerable.Range(0,10).Count(r=>Cells[9*r+f]==p)>1);
                head=prefix+(stacks?FileNo(x):Han(p));
            }
        }
        string action=dy==0?"平":dy>0?"进":"退";
        return head+action+(nx==x?Number(Math.Abs(dy)):FileNo(nx));
    }

    internal static string Normalize(string s)
    {
        const string old="１２３４５６７８９一二三四五六七八九車俥馬傌砲帥將進後";
        const string alt="123456789123456789车车马马炮帅将进后";
        var sb=new StringBuilder();
        foreach (char c in (s??"").ToLowerInvariant())
        {
            if (char.IsWhiteSpace(c)||"-→>.x×+".IndexOf(c)>=0) continue;
            int k=old.IndexOf(c);
            sb.Append(k>=0 ? alt[k] : c);
        }
        return sb.ToString();
    }
    public Move Resolve(string s)
    {
        var moves=Legal();
        string n=Normalize(s);
        if (Regex.IsMatch(n, "^[a-i][0-9][a-i][0-9]$"))
        {
            var m=Move.Parse(n);
            if (moves.Contains(m)) return m;
            char p=Cells[m.From];
            string why=p==0?"起点没有棋子":IsRed(p)!=Red?"起点是对方棋子":
                Check(Red)?"该着不能解将":"该着不符合走法，或会使己方被将军";
            string choices=string.Join(" ",moves.Where(v=>v.From==m.From));
            throw new GameError("illegal_move",why+"。"+(choices.Length>0?"可走 "+choices:"请用 xq moves 查看合法着法。"));
        }
        var candidates=moves.Where(m=>Normalize(Notation(m))==n).ToList();
        if (candidates.Count==1) return candidates[0];
        throw new GameError("illegal_move", candidates.Count>1?"记谱有歧义，请用坐标。":
            "找不到这个合法着法。请用 xq moves 查看，示例 h2e2 或 炮二平五。");
    }
}
