using System.Text;
using LexiPop.Services;

var directory = Path.Combine(Directory.GetCurrentDirectory(), ".tmp",
    "LexiPop-DictionaryTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);

try
{
    var path = Path.Combine(directory, "dict.bin");
    using (var stream = File.Create(path))
    using (var writer = new BinaryWriter(stream))
    {
        writer.Write(Encoding.ASCII.GetBytes("LXPD"));
        writer.Write((ushort)1);
        writer.Write(1);
        WriteUtf8(writer, "cat");
        WriteUtf8(writer, "");
        var translation = Encoding.UTF8.GetBytes("猫");
        writer.Write((uint)translation.Length);
        writer.Write(translation);
        writer.Write((byte)1);
        writer.Write((byte)0);
        writer.Write((uint)0);
        writer.Write((uint)0);
    }

    var dictionary = DictionaryStore.TryLoad(path)
        ?? throw new Exception("隔离词库未能加载");
    Require(dictionary.Lookup("cat")?.Word == "cat", "原形未命中");
    Require(dictionary.Lookup("cats")?.Word == "cat", "小写复数未命中");
    Require(dictionary.Lookup("CATS")?.Word == "cat", "大写复数未命中");
    Require(dictionary.Lookup("Cats")?.Word == "cat", "首字母大写复数未命中");
    Require(dictionary.Lookup("dogs") is null, "无关词错误命中");
    Console.WriteLine("词库复数查找检查通过。");
}
finally
{
    Directory.Delete(directory, recursive: true);
}

static void WriteUtf8(BinaryWriter writer, string value)
{
    var bytes = Encoding.UTF8.GetBytes(value);
    writer.Write((ushort)bytes.Length);
    writer.Write(bytes);
}

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
