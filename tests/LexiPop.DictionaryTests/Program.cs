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
        var words = new[] { "cat", "cat!", "cat's", "bird", "bird'", "run", "stop", "sit", "cal", "study", "die", "dy" };
        writer.Write(words.Length);
        foreach (var word in words)
        {
            WriteUtf8(writer, word);
            WriteUtf8(writer, "");
            var translation = Encoding.UTF8.GetBytes("测试释义");
            writer.Write((uint)translation.Length);
            writer.Write(translation);
            writer.Write((byte)1);
            writer.Write((byte)0);
            writer.Write((uint)0);
            writer.Write((uint)0);
        }
    }

    var dictionary = DictionaryStore.TryLoad(path)
        ?? throw new Exception("隔离词库未能加载");
    Require(dictionary.Lookup("cat")?.Word == "cat", "原形未命中");
    Require(dictionary.Lookup("cats")?.Word == "cat", "小写复数未命中");
    Require(dictionary.Lookup("CATS")?.Word == "cat", "大写复数未命中");
    Require(dictionary.Lookup("Cats")?.Word == "cat", "首字母大写复数未命中");
    Require(dictionary.Lookup("cat,")?.Word == "cat", "句末逗号未回退到单词");
    Require(dictionary.Lookup("“cat,”")?.Word == "cat", "引号与句末逗号未回退到单词");
    Require(dictionary.Lookup("“CATS”")?.Word == "cat", "引号中的大写复数未命中");
    Require(dictionary.Lookup("“ cat ”")?.Word == "cat", "引号与词之间的空格未去除");
    Require(dictionary.Lookup(" (running). ")?.Word == "run", "括号与句末标点中的词形未命中");
    Require(dictionary.Lookup("cat!")?.Word == "cat!", "带标点的原有词条未优先命中");
    Require(dictionary.Lookup("cat's")?.Word == "cat's", "所有格原有词条未优先命中");
    Require(dictionary.Lookup("bird's")?.Word == "bird", "直引号所有格未回退到原形");
    Require(dictionary.Lookup("bird'")?.Word == "bird'", "直引号结尾的原有词条未优先命中");
    Require(dictionary.Lookup("“BIRD’S,”")?.Word == "bird", "弯引号所有格与句末标点未回退到原形");
    Require(dictionary.Lookup("bird's nest") is null, "多词所有格选区错误命中单词");
    Require(dictionary.Lookup("cat dog.") is null, "多词选区错误命中单词");
    Require(dictionary.Lookup("cat#") is null, "词内符号被当作句末标点移除");
    Require(dictionary.Lookup("running")?.Word == "run", "双写辅音 ing 未命中");
    Require(dictionary.Lookup("RUNNING")?.Word == "run", "大写双写辅音 ing 未命中");
    Require(dictionary.Lookup("stopped")?.Word == "stop", "双写辅音 ed 未命中");
    Require(dictionary.Lookup("SITTING")?.Word == "sit", "另一种双写辅音 ing 未命中");
    Require(dictionary.Lookup("studied")?.Word == "study", "ied 过去式未还原为 y 结尾原形");
    Require(dictionary.Lookup("STUDIED")?.Word == "study", "大写 ied 过去式未还原为 y 结尾原形");
    Require(dictionary.Lookup("died")?.Word == "die", "现有去 d 候选未优先于 ied 到 y 候选");
    Require(dictionary.Lookup("calling") is null, "普通双 l 词错误还原为 cal");
    Require(dictionary.Lookup("dogs") is null, "无关词错误命中");

    var invalidPath = Path.Combine(directory, "invalid-length.bin");
    using (var stream = File.Create(invalidPath))
    using (var writer = new BinaryWriter(stream))
    {
        writer.Write(Encoding.ASCII.GetBytes("LXPD"));
        writer.Write((ushort)1);
        writer.Write(1);
        WriteUtf8(writer, "cat");
        WriteUtf8(writer, "");
        writer.Write(uint.MaxValue);
        writer.Write((byte)1);
        writer.Write((byte)0);
        writer.Write((uint)0);
        writer.Write((uint)0);
    }
    Require(DictionaryStore.TryLoad(invalidPath) is null,
        "超出有符号整数范围的译文长度被当成空译文加载");

    var invalidCountPath = Path.Combine(directory, "invalid-count.bin");
    using (var stream = File.Create(invalidCountPath))
    using (var writer = new BinaryWriter(stream))
    {
        writer.Write(Encoding.ASCII.GetBytes("LXPD"));
        writer.Write((ushort)1);
        writer.Write(5_000_000);
    }
    var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    Require(DictionaryStore.TryLoad(invalidCountPath) is null,
        "记录数超过文件容量的词库被加载");
    Require(GC.GetAllocatedBytesForCurrentThread() - allocatedBefore < 10_000_000,
        "损坏词库在拒绝前分配了过大的字典");

    var invalidUtf8Path = Path.Combine(directory, "invalid-utf8.bin");
    using (var stream = File.Create(invalidUtf8Path))
    using (var writer = new BinaryWriter(stream))
    {
        writer.Write(Encoding.ASCII.GetBytes("LXPD"));
        writer.Write((ushort)1);
        writer.Write(1);
        writer.Write((ushort)2);
        writer.Write(new byte[] { 0xC3, 0x28 });
        WriteUtf8(writer, "");
        writer.Write((uint)0);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((uint)0);
        writer.Write((uint)0);
    }
    Require(DictionaryStore.TryLoad(invalidUtf8Path) is null,
        "无效 UTF-8 词条被替换字符掩盖并加载");
    Console.WriteLine("词库查找与损坏记录校验通过。");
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
