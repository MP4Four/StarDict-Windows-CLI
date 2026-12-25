using System.IO.MemoryMappedFiles;
using System.Text;

public sealed class StarDictEngine : IDisposable
{
    private readonly string _idxPath;
    private readonly string _dictPath;
    private readonly MemoryMappedFile _mmf;
    private readonly MemoryMappedViewAccessor _accessor;
    private readonly long _idxSize;
    private readonly List<IndexEntry> _entries = new();
    private readonly record struct IndexEntry(string Word, long Position, uint Offset, uint Size);

    public string BookName { get; }

    public StarDictEngine(string ifoPath)
    {
        _idxPath = Path.ChangeExtension(ifoPath, ".idx");
        _dictPath = Path.ChangeExtension(ifoPath, ".dict");
        BookName = ParseBookName(ifoPath);
        _idxSize = new FileInfo(_idxPath).Length;
        _mmf = MemoryMappedFile.CreateFromFile(_idxPath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        _accessor = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
    }

    // Index metadata is decoded once. Definitions stay on disk until a result is selected.
    public void PreloadWords()
    {
        if (_entries.Count > 0) return;
        long current = 0;
        var buffer = new byte[4096];
        while (current < _idxSize)
        {
            long start = current;
            int length = 0;
            while (current < _idxSize)
            {
                byte b = _accessor.ReadByte(current++);
                if (b == 0) break;
                if (length == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
                buffer[length++] = b;
            }
            if (current + 8 > _idxSize) throw new InvalidDataException($"Invalid index entry in {_idxPath}");
            string word = Encoding.UTF8.GetString(buffer, 0, length);
            uint offset = ReadUInt32(current);
            uint size = ReadUInt32(current + 4);
            _entries.Add(new IndexEntry(word, start, offset, size));
            current += 8;
        }
    }

    public string? Lookup(string word)
    {
        int low = 0, high = _entries.Count - 1;
        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            int cmp = string.Compare(word, _entries[mid].Word, StringComparison.OrdinalIgnoreCase);
            if (cmp == 0) return ExtractDefinition(_entries[mid]);
            if (cmp < 0) high = mid - 1; else low = mid + 1;
        }
        return null;
    }

    public List<string> GetFuzzySuggestions(string input, int limit = 20)
    {
        if (limit <= 0) return new List<string>();
        var suggestions = new List<string>(limit);
        int low = LowerBound(input);
        for (int i = low; i < _entries.Count && suggestions.Count < limit; i++)
        {
            if (!_entries[i].Word.StartsWith(input, StringComparison.OrdinalIgnoreCase)) break;
            suggestions.Add(_entries[i].Word);
        }
        if (suggestions.Count == limit) return suggestions;

        var present = new HashSet<string>(suggestions, StringComparer.OrdinalIgnoreCase);
        var fuzzy = new List<(string Word, int Distance)>();
        foreach (var entry in _entries)
        {
            if (present.Contains(entry.Word) || Math.Abs(entry.Word.Length - input.Length) >= 3) continue;
            int distance = FuzzyMatcher.GetDistance(input, entry.Word, 2);
            if (distance < 3) fuzzy.Add((entry.Word, distance));
        }
        foreach (var match in fuzzy.OrderBy(x => x.Distance).ThenBy(x => x.Word, StringComparer.OrdinalIgnoreCase).Take(limit - suggestions.Count))
            if (present.Add(match.Word)) suggestions.Add(match.Word);
        return suggestions;
    }

    private int LowerBound(string word)
    {
        int low = 0, high = _entries.Count;
        while (low < high)
        {
            int mid = low + ((high - low) >> 1);
            if (string.Compare(_entries[mid].Word, word, StringComparison.OrdinalIgnoreCase) < 0) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    private string ExtractDefinition(IndexEntry entry)
    {
        using var fs = new FileStream(_dictPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
        fs.Seek(entry.Offset, SeekOrigin.Begin);
        byte[] data = new byte[entry.Size];
        int read = 0;
        while (read < data.Length)
        {
            int count = fs.Read(data, read, data.Length - read);
            if (count == 0) throw new EndOfStreamException($"Truncated definition in {_dictPath}");
            read += count;
        }
        return Encoding.UTF8.GetString(data);
    }

    private uint ReadUInt32(long pos) =>
        ((uint)_accessor.ReadByte(pos) << 24) |
        ((uint)_accessor.ReadByte(pos + 1) << 16) |
        ((uint)_accessor.ReadByte(pos + 2) << 8) |
        _accessor.ReadByte(pos + 3);

    private static string ParseBookName(string path)
    {
        foreach (var line in File.ReadLines(path))
            if (line.StartsWith("bookname=", StringComparison.Ordinal)) return line[9..].Trim();
        return Path.GetFileNameWithoutExtension(path);
    }

    public void Dispose() { _accessor.Dispose(); _mmf.Dispose(); }
}
