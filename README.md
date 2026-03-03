# StarDict Windows CLI

*nix platform has *sdcv*, I want its alternative, so this project emerges.

A high performance command-line dictionary tool, support multiple dic query, fuzzy pattern and memory mapping.

一个用 C# 开发的高性能 Windows 命令行词典工具，支持多词典查询、模糊匹配和内存映射。

## 功能特性
- **高性能**: 使用 Memory Mapped Files，秒开大型词典。
- **模糊搜索**: 集成 Levenshtein 算法，支持拼写容错。
- **多词典**: 自动扫描 `~/.stardict/dic` 目录下的所有词典。

## 安装说明
1. 下载 Release 版本的 .exe 文件。
2. 将词典文件放入 `%USERPROFILE%\.stardict\dic` 目录下。
3. 将程序路径加入系统环境变量 PATH。

## 使用
`stardict-cli.exe word`
