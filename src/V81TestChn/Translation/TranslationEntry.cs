using System.Collections.Generic;

namespace V81TestChn;

public sealed class TranslationEntry
{
    public string? context { get; set; }
    public string? cfg_kind { get; set; }
    public string source { get; set; } = string.Empty;
    public string target { get; set; } = string.Empty;
    public string mode { get; set; } = "translate";
    public string note { get; set; } = string.Empty;
}

public sealed class TranslationFile
{
    public int version { get; set; } = 1;
    public string locale { get; set; } = "zh-CN";
    public TranslationEntry[] entries { get; set; } = new TranslationEntry[0];
    public List<TranslationEntry>? additions { get; set; }
    public List<TranslationEntry>? contextual_entries { get; set; }
}

