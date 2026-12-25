using System.Text;
using System.Text.Json;

internal static class Program
{
    private sealed class Options
    {
        public bool Help, Version, List, NonInteractive, Json, Exact, OnlyDataDir;
        public string? Dictionary, DataDir, Query;
    }
    private sealed record Suggestion(string Word, StarDictEngine Engine);
    private sealed record Result(string Dictionary, string Word, string Definition);

    private static int Main(string[] args)
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;
        if (!TryParse(args, out var options, out var error)) { Console.Error.WriteLine(error); ShowHelp(); return 2; }
        if (options.Help) { ShowHelp(); return 0; }
        if (options.Version) { Console.WriteLine("StarDictCli 1.0.0"); return 0; }

        string userDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".stardict", "dic");
        string dicRoot = options.DataDir ?? userDir;
        if (!Directory.Exists(dicRoot)) { Console.Error.WriteLine($"Dictionary directory not found: {dicRoot}"); return 1; }

        var engines = new List<StarDictEngine>();
        try
        {
            foreach (string ifo in Directory.EnumerateFiles(dicRoot, "*.ifo", SearchOption.AllDirectories))
            {
                try
                {
                    var engine = new StarDictEngine(ifo);
                    if (options.Dictionary is not null && !string.Equals(engine.BookName, options.Dictionary, StringComparison.OrdinalIgnoreCase)) { engine.Dispose(); continue; }
                    engine.PreloadWords();
                    engines.Add(engine);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                { Console.Error.WriteLine($"Skipping {Path.GetFileName(ifo)}: {ex.Message}"); }
            }
            if (!options.OnlyDataDir && options.DataDir is not null && Directory.Exists(userDir) && !string.Equals(Path.GetFullPath(userDir), Path.GetFullPath(dicRoot), StringComparison.OrdinalIgnoreCase))
                LoadDictionaries(userDir, options.Dictionary, engines);

            if (options.List)
            {
                foreach (var e in engines) Console.WriteLine(e.BookName);
                return engines.Count == 0 ? 1 : 0;
            }
            if (engines.Count == 0) { Console.Error.WriteLine("No dictionaries found."); return 1; }
            if (options.Query is null) { ShowHelp(); return 2; }

            var results = new List<Result>();
            foreach (var engine in engines)
            {
                string? definition = engine.Lookup(options.Query);
                if (definition is not null) results.Add(new Result(engine.BookName, options.Query, definition));
            }
            if (results.Count == 0 && !options.Exact)
            {
                var suggestions = engines.SelectMany(e => e.GetFuzzySuggestions(options.Query).Select(w => new Suggestion(w, e))).ToList();
                if (suggestions.Count > 0)
                {
                    if (options.NonInteractive) results.AddRange(suggestions.Select(s => new Result(s.Engine.BookName, s.Word, s.Engine.Lookup(s.Word) ?? "")));
                    else
                    {
                        Console.ForegroundColor = ConsoleColor.Cyan;
                        Console.WriteLine($"Similar words for {options.Query}:"); Console.ResetColor();
                        for (int i = 0; i < suggestions.Count; i++) Console.WriteLine($"{i + 1,2}. {suggestions[i].Engine.BookName}  {suggestions[i].Word}");
                        Console.Write("Select [1, 0 to cancel]: ");
                        string? input = Console.ReadLine()?.Trim();
                        int choice = string.IsNullOrEmpty(input) ? 1 : int.TryParse(input, out int parsed) ? parsed : -1;
                        if (choice > 0 && choice <= suggestions.Count)
                        {
                            var selected = suggestions[choice - 1];
                            string? definition = selected.Engine.Lookup(selected.Word);
                            if (definition is not null) results.Add(new Result(selected.Engine.BookName, selected.Word, definition));
                        }
                    }
                }
            }
            if (results.Count == 0) return 1;
            if (options.Json) Console.WriteLine(JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
            else foreach (var result in results) PrintResult(result);
            return 0;
        }
        finally { foreach (var engine in engines) engine.Dispose(); }
    }

    private static void LoadDictionaries(string root, string? book, List<StarDictEngine> engines)
    {
        foreach (string ifo in Directory.EnumerateFiles(root, "*.ifo", SearchOption.AllDirectories))
        {
            try
            {
                var engine = new StarDictEngine(ifo);
                if (book is not null && !string.Equals(engine.BookName, book, StringComparison.OrdinalIgnoreCase)) { engine.Dispose(); continue; }
                engine.PreloadWords(); engines.Add(engine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            { Console.Error.WriteLine($"Skipping {Path.GetFileName(ifo)}: {ex.Message}"); }
        }
    }

    private static bool TryParse(string[] args, out Options options, out string error)
    {
        options = new Options(); error = "";
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string Value(string name)
            {
                int equals = arg.IndexOf('=');
                if (equals >= 0 && equals < arg.Length - 1) return arg[(equals + 1)..];
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-')) return args[++i];
                throw new ArgumentException($"Option {name} requires a value.");
            }
            try
            {
                switch (arg)
                {
                    case "-h": case "--help": options.Help = true; break;
                    case "-v": case "--version": options.Version = true; break;
                    case "-l": case "--list-dicts": options.List = true; break;
                    case "-n": case "--non-interactive": options.NonInteractive = true; break;
                    case "-j": case "--json-output": case "--json": options.Json = true; break;
                    case "-e": case "--exact-search": options.Exact = true; break;
                    case "-0": case "--utf8-output": Console.OutputEncoding = Encoding.UTF8; break;
                    case "-1": case "--utf8-input": Console.InputEncoding = Encoding.UTF8; break;
                    case "-x": case "--only-data-dir": options.OnlyDataDir = true; break;
                    case "-u": case "--use-dict": options.Dictionary = Value(arg); break;
                    case "-2": case "--data-dir": options.DataDir = Value(arg); break;
                    default:
                        if (arg.StartsWith("--use-dict=")) options.Dictionary = arg[11..];
                        else if (arg.StartsWith("--data-dir=")) options.DataDir = arg[11..];
                        else if (arg.StartsWith('-')) throw new ArgumentException($"Unknown option: {arg}");
                        else if (options.Query is null) options.Query = arg;
                        else throw new ArgumentException("Only one search word is supported.");
                        break;
                }
            }
            catch (ArgumentException ex) { error = ex.Message; return false; }
        }
        return true;
    }

    private static void PrintResult(Result result)
    {
        Console.ForegroundColor = ConsoleColor.DarkCyan;
        Console.WriteLine($"\n━━ {result.Dictionary} ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.Write("◆ ");
        Console.ForegroundColor = ConsoleColor.White;
        Console.WriteLine(result.Word);
        Console.ResetColor();
        PrintFormattedDefinition(result.Definition);
    }

    private static void PrintFormattedDefinition(string definition)
    {
        // StarDict plain text entries commonly use LF for fields, '*' for example lines,
        // and dictionary-specific markers such as n., v., phonetic brackets, and numbered senses.
        string text = definition.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n');
        bool previousExample = false;
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd();
            string trimmed = line.TrimStart();
            if (trimmed.Length == 0) { Console.WriteLine(); previousExample = false; continue; }

            bool example = trimmed.StartsWith('*') || LooksLikeExample(trimmed);
            // Start a fresh paragraph after an example when the next line begins a new sense.
            if (!example && previousExample && IsSense(trimmed)) Console.WriteLine();
            if (example && !previousExample) Console.WriteLine();
            if (trimmed.StartsWith('*')) line = line[..(line.Length - trimmed.Length)] + "  " + trimmed[1..].TrimStart();
            else if (LooksLikeExample(trimmed)) line = "  " + trimmed;

            PrintDefinitionLine(line, example, trimmed);
            previousExample = example;
        }
        Console.ResetColor();
    }

    private static void PrintDefinitionLine(string line, bool example, string? classification = null)
    {
        string text = classification ?? line.TrimStart();
        if (IsPhonetic(text)) Console.ForegroundColor = ConsoleColor.DarkGray;
        else if (IsPartOfSpeech(text)) Console.ForegroundColor = ConsoleColor.Magenta;
        else if (IsSense(text)) Console.ForegroundColor = ConsoleColor.Cyan;
        else if (example) Console.ForegroundColor = ConsoleColor.Green;
        else if (ContainsCjk(text)) Console.ForegroundColor = ConsoleColor.Gray;
        else Console.ResetColor();
        Console.WriteLine(line);
        Console.ResetColor();
    }

    private static bool IsPhonetic(string line) =>
        (line.StartsWith('/') && line.Contains('/')) || (line.StartsWith('[') && line.Contains(']'));

    private static bool IsPartOfSpeech(string line)
    {
        string value = line.TrimEnd('.').Trim();
        return value.Length is > 0 and < 24 &&
            (value is "n" or "v" or "vt" or "vi" or "adj" or "adv" or "prep" or "pron" or "conj" or "interj" or "aux" ||
             value.StartsWith("名", StringComparison.Ordinal) || value.StartsWith("动", StringComparison.Ordinal) || value.StartsWith("形", StringComparison.Ordinal));
    }

    private static bool IsSense(string line) =>
        (line.Length > 1 && char.IsDigit(line[0]) && (line[1] == '.' || line[1] == ' ' || line[1] == '[')) ||
        (line.Length >= 3 && line[0] == '(' && char.IsLetter(line[1]) && line[2] == ')');

    private static bool LooksLikeExample(string line) =>
        line.Length > 8 && !ContainsCjk(line) && (line.EndsWith('.') || line.EndsWith('!') || line.EndsWith('?')) &&
        line.Contains(' ');

    private static bool ContainsCjk(string value) => value.Any(c => c is >= '\u3400' and <= '\u9fff');

    private static void ShowHelp()
    {
        Console.WriteLine("StarDictCli - StarDict command-line dictionary\n\nUsage: sd [OPTIONS] WORD\n");
        Console.WriteLine("Help Options:\n  -h, --help                     Show help options\n\nApplication Options:");
        Console.WriteLine("  -v, --version                  Display version information and exit\n  -l, --list-dicts               Display available dictionaries and exit\n  -u, --use-dict=BOOKNAME        Search only this dictionary\n  -n, --non-interactive          Do not prompt; print all suggestions\n  -j, --json-output              Print results as JSON\n      --json                     Alias for --json-output\n  -e, --exact-search             Return exact matches only\n  -0, --utf8-output              Use UTF-8 output\n  -1, --utf8-input               Read input as UTF-8\n  -2, --data-dir=PATH            Use this dictionary data directory\n  -x, --only-data-dir            Use only dictionaries in data-dir");
    }
}
