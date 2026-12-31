using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Xiangqi;

public static class Starter
{
    public static string[] Create(string destination)
    {
        destination=Path.GetFullPath(destination);
        if(Directory.Exists(destination)&&Directory.EnumerateFileSystemEntries(destination).Any())
            throw new GameError("exists","请指定新的参赛目录，原文件会保留。");
        var asm=Assembly.GetExecutingAssembly();
        var names=asm.GetManifestResourceNames().Where(n=>n.StartsWith("Sample.",StringComparison.Ordinal)).OrderBy(n=>n).ToArray();
        if(names.Length==0)throw new GameError("examples_missing","本版本未包含参赛示例。");
        Directory.CreateDirectory(destination);
        foreach(string name in names)
        {
            using var input=asm.GetManifestResourceStream(name);
            using var file=new FileStream(Path.Combine(destination,name.Substring(7)),FileMode.CreateNew,FileAccess.Write);
            input.CopyTo(file);
        }
        return names.Select(n=>n.Substring(7)).ToArray();
    }
}
