using System.IO.MemoryMappedFiles;
using System.Text;

public class StarDictEngine : IDisposable
{
    private readonly string _idxPath;
    private readonly string _dictPath;
    private MemoryMappedFile _mmf;
    private MemoryMappedViewAccessor _accessor;
    private long _idxSize;

    private List<string> _wordCache = new List<string>();

    public string BookName { get; private set; }

    private struct IndexEntry
    {
        public string Word;
        public long Position; // 在 .idx 文件中的起始字节位置
    }

    private List<IndexEntry> _cachedEntries = new List<IndexEntry>();

    public void PreloadWords()
    {
        if (_cachedEntries.Count > 0) return;

        long current = 0;
        while (current < _idxSize)
        {
            long entryStart = current; // 记录当前条目的起始位置

            List<byte> bytes = new List<byte>();
            byte b;
            while (current < _idxSize && (b = _accessor.ReadByte(current++)) != 0)
            {
                bytes.Add(b);
            }

            string word = Encoding.UTF8.GetString(bytes.ToArray());
            _cachedEntries.Add(new IndexEntry { Word = word, Position = entryStart });

            current += 8; // 跳过 4字节 Offset 和 4字节 Size
        }
    }

    public StarDictEngine(string ifoPath)
    {
        _idxPath = ifoPath.Replace(".ifo", ".idx");
        _dictPath = ifoPath.Replace(".ifo", ".dict");
        BookName = ParseBookName(ifoPath);

        _idxSize = new FileInfo(_idxPath).Length;
        _mmf = MemoryMappedFile.CreateFromFile(_idxPath, FileMode.Open);
        _accessor = _mmf.CreateViewAccessor();
    }

    private string ParseBookName(string path)
    {
        foreach (var line in File.ReadLines(path))
            if (line.StartsWith("bookname=")) return line.Split('=')[1];
        return Path.GetFileNameWithoutExtension(path);
    }

    public string Lookup(string word)
    {
        int low = 0;
        int high = _cachedEntries.Count - 1;

        while (low <= high)
        {
            int mid = low + (high - low) / 2;
            var entry = _cachedEntries[mid];

            int cmp = string.Compare(word, entry.Word, StringComparison.OrdinalIgnoreCase);

            if (cmp == 0)
            {
                // 找到单词后，去 .idx 文件的准确位置读取 Offset 和 Size
                var fullData = ReadEntryAt(entry.Position);
                return ExtractDefinition(fullData.offset, fullData.size);
            }

            if (cmp < 0) high = mid - 1;
            else low = mid + 1;
        }
        return null;
    }

    private (string word, uint offset, uint size) ReadEntryAt(long pos)
    {
        long current = pos;
        List<byte> bytes = new List<byte>();
        byte b;

        // 1. 读取单词直到遇到 \0
        while (current < _idxSize && (b = _accessor.ReadByte(current++)) != 0)
        {
            bytes.Add(b);
        }

        string word = Encoding.UTF8.GetString(bytes.ToArray());

        // 2. 关键点：\0 之后紧跟的是 4字节 offset 和 4字节 size
        // 我们必须确保读取的是接下来的 8 个字节
        byte[] data = new byte[8];
        _accessor.ReadArray(current, data, 0, 8);

        // StarDict 永远是大端序 (Big-Endian)
        uint offset = ConvertToUInt32(data, 0);
        uint size = ConvertToUInt32(data, 4);
        return (word, offset, size);
    }

    private uint ConvertToUInt32(byte[] buffer, int startIndex)
    {
        // 提取 4 个字节
        byte[] segment = new byte[4];
        Array.Copy(buffer, startIndex, segment, 0, 4);

        // 如果系统是小端序（Windows 几乎都是），则翻转
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(segment);
        }

        return BitConverter.ToUInt32(segment, 0);
    }

    private string ExtractDefinition(uint offset, uint size)
    {
        using var fs = new FileStream(_dictPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        fs.Seek(offset, SeekOrigin.Begin);
        byte[] buffer = new byte[size];
        fs.Read(buffer, 0, (int)size);
        return Encoding.UTF8.GetString(buffer);
    }

    public List<string> GetFuzzySuggestions(string input, int limit = 20)
    {
        // 1. 优先找前缀匹配的词（比如输入 appl，找到 apple, apply）
        var suggestions = _cachedEntries
            .Where(e => e.Word.StartsWith(input, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Word)
            .Take(limit)
            .ToList();

        // 2. 如果前缀匹配不够多，再通过编辑距离（Levenshtein）找拼写相近的词
        if (suggestions.Count < limit)
        {
            var fuzzy = _cachedEntries
                .Select(e => new {
                    e.Word,
                    Distance = FuzzyMatcher.GetDistance(input.ToLower(), e.Word.ToLower())
                })
                // 只保留差异较小的词（例如长度差异在 2 以内，且编辑距离小于 3）
                .Where(x => x.Distance < 3)
                .OrderBy(x => x.Distance)
                .Select(x => x.Word)
                .Take(limit - suggestions.Count);

            suggestions.AddRange(fuzzy);
        }

        return suggestions.Distinct().ToList();
    }

    public void Dispose()
    {
        _accessor?.Dispose();
        _mmf?.Dispose();
    }
}