using System.Text;

class Program
{
    struct Suggestion
    {
        public string Word;
        public StarDictEngine Engine;
    }

    static void Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args[0] == "-h" || args[0] == "--help")
        {
            ShowHelp();
            return;
        }

        string target = args[0];
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dicRoot = Path.Combine(home, ".stardict", "dic");

        // 1. 加载所有词典并预载单词索引
        var engines = Directory.GetFiles(dicRoot, "*.ifo", SearchOption.AllDirectories)
                               .Select(ifo => new StarDictEngine(ifo)).ToList();
        engines.ForEach(e => e.PreloadWords());

        // 2. 尝试精确查找
        var exactEngines = engines.Where(e => e.Lookup(target) != null).ToList();
        if (exactEngines.Any())
        {
            foreach (var e in exactEngines) PrintResult(e.BookName, e.Lookup(target), target);
        }
        else
        {
            // 3. 模糊匹配逻辑
            var suggestions = new List<Suggestion>();
            foreach (var engine in engines)
            {
                var similiar = engine.GetFuzzySuggestions(target);
                foreach (var s in similiar)
                    suggestions.Add(new Suggestion { Word = s, Engine = engine });
            }

            if (suggestions.Any())
            {
                Console.WriteLine($"Found {suggestions.Count} items, similar to {target}.");
                for (int i = 0; i < suggestions.Count; i++)
                {
                    // Console.WriteLine($"{i,2}) {suggestions[i].Engine.BookName} --> {suggestions[i].Word}");
                    // 使用暗灰色显示书名，亮白色显示单词
                    Console.Write($"{i,2}) ");
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    Console.Write($"{suggestions[i].Engine.BookName} --> ");
                    Console.ForegroundColor = ConsoleColor.White;
                    Console.WriteLine(suggestions[i].Word);
                    Console.ResetColor();
                }

                Console.Write("\nYour choice[-1 to abort]: ");
                string? input = Console.ReadLine();
                if (int.TryParse(input, out int choice) && choice >= 0 && choice < suggestions.Count)
                {
                    var sel = suggestions[choice];
                    PrintResult(sel.Engine.BookName, sel.Engine.Lookup(sel.Word), sel.Word);
                }
            }
            else { Console.WriteLine("Nothing found."); }
        }
        engines.ForEach(e => e.Dispose());
    }

    static void PrintResult(string title, string content, string word)
    {
        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"\n>> {title}");
        Console.WriteLine($"\n-->> {word}");
        Console.ResetColor();
        Console.WriteLine(content);
    }

    static void ShowHelp()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dicPath = Path.Combine(home, ".stardict", "dic");

        Console.WriteLine("StarDict 命令行词典 (C# 版)");
        Console.WriteLine("用法: sd <单词> [选项]");
        Console.WriteLine("\n选项:");
        Console.WriteLine("  -h, --help      显示此帮助信息");
        Console.WriteLine("\n词典位置:");
        Console.WriteLine($"  程序默认从以下路径加载词典:\n  {dicPath}");
        Console.WriteLine("\n说明:");
        Console.WriteLine("    词典可以从 `https://stardict.uber.space' 自己下载\n");
        Console.WriteLine("  1. 请确保词典包含 .ifo, .idx 和 .dict 文件。");
        Console.WriteLine("  2. 如果是 .dict.dz 格式，请先解压为 .dict。");
        Console.WriteLine("  3. 支持精确匹配和模糊推荐。");
    }
}