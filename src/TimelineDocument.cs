using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameDevTools;

/// <summary>故事时间轴中的时间点、时间段或时代，日期采用双精度故事年，与现实秒数无关。</summary>
public sealed class TimelineEntry
{
    /// <summary>条目的稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>条目类型：point、period、era。</summary>
    public string Kind { get; set; } = "point";
    /// <summary>关键时间的归档名称。</summary>
    public string Name { get; set; } = "新时间点";
    /// <summary>起始绝对故事年，不随纪年零点移动。</summary>
    public double Start { get; set; }
    /// <summary>结束绝对故事年；时间点与起始年一致。</summary>
    public double End { get; set; }
    /// <summary>背景设定说明。</summary>
    public string Description { get; set; } = "";
    /// <summary>卡片相对日期中心的水平布局偏移，单位为编辑器像素。</summary>
    public double CardOffset { get; set; }
    /// <summary>卡片相对基础轴线的竖直布局位置，单位为编辑器像素。</summary>
    public double CardY { get; set; } = 110;
    /// <summary>时代轴的 RGBA 颜色。</summary>
    public string Color { get; set; } = "76b5df";
    /// <summary>保留未来版本扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>每个游戏项目的一条背景故事主时间轴，包含纪年基准、刻度与条目。</summary>
public sealed class TimelineDocument
{
    /// <summary>时间线文件格式标识。</summary>
    public string Format { get; set; } = "GameDevTools.Timeline";
    /// <summary>当前格式版本。</summary>
    public int Version { get; set; } = 1;
    /// <summary>显示为纪年零年的绝对故事年。</summary>
    public double ZeroYear { get; set; }
    /// <summary>最小刻度及拖动吸附步长，单位为故事年。</summary>
    public double BasicStep { get; set; } = 1;
    /// <summary>整个游戏背景故事的时间记录。</summary>
    public List<TimelineEntry> Entries { get; set; } = new();
    /// <summary>保留未来版本扩展字段。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
    /// <summary>可编辑日期的安全范围。</summary>
    public const double Limit = 1000000000;

    /// <summary>序列化为统一格式的 UTF-8 JSON 内容。</summary>
    public string Json() => JsonSerializer.Serialize(this, LevelDocument.Options);

    /// <summary>解析并验证日期、标识和布局，错误文件不覆盖当前草稿。</summary>
    public static TimelineDocument Parse(string json)
    {
        var doc = JsonSerializer.Deserialize<TimelineDocument>(json.TrimStart('\uFEFF'), LevelDocument.Options) ?? throw new InvalidDataException("时间线为空。");
        if (doc.Format != "GameDevTools.Timeline" || doc.Version != 1) throw new InvalidDataException("不支持的时间线文件版本。");
        if (!Finite(doc.ZeroYear) || !double.IsFinite(doc.BasicStep) || doc.BasicStep is < .01 or > 1000000 || doc.Entries == null) throw new InvalidDataException("纪年零点或基本刻度无效。");
        var ids = new HashSet<string>();
        foreach (var e in doc.Entries)
        {
            if (e == null || string.IsNullOrWhiteSpace(e.Id) || !ids.Add(e.Id) || e.Kind is not ("point" or "period" or "era") || string.IsNullOrWhiteSpace(e.Name) || e.Description == null || !Finite(e.Start) || !Finite(e.End) || !double.IsFinite(e.CardOffset) || Math.Abs(e.CardOffset) > 10000000 || !double.IsFinite(e.CardY) || Math.Abs(e.CardY) > 10000000 || e.Color == null || !System.Text.RegularExpressions.Regex.IsMatch(e.Color, "^[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$")) throw new InvalidDataException("时间条目的类型、名称、日期、颜色或布局无效。");
            if (e.Kind == "point" ? e.Start != e.End : e.End <= e.Start) throw new InvalidDataException("时间段和时代的结束时间必须晚于开始时间。");
            if (e.Kind == "era" && doc.Entries.Any(other => other != e && other.Kind == "era" && other.Start < e.End && other.End > e.Start)) throw new InvalidDataException("时代不可重叠；相邻时代可以共用交界年份。");
        }
        return doc;
    }

    /// <summary>判断故事日期是否为范围内的有限数。</summary>
    public static bool Finite(double value) => double.IsFinite(value) && Math.Abs(value) <= Limit;

    /// <summary>将绝对故事年转为正纪年或纪年前的两位小数文本。</summary>
    public string Year(double absolute) => absolute < ZeroYear ? "纪年前 " + Number(ZeroYear - absolute) + " 年" : Number(absolute - ZeroYear) + " 年";

    /// <summary>统一使用两位小数显示故事年份。</summary>
    public static string Number(double value) => value.ToString("F2", CultureInfo.InvariantCulture);

    /// <summary>返回年份所属时代及其纪年；时代采用左闭右开区间，交界年归新纪元。</summary>
    public string EraYear(double absolute)
    {
        var era = Entries.FirstOrDefault(e => e.Kind == "era" && e.Start <= absolute && absolute < e.End);
        return era == null ? "未划分时代" : era.Name + " " + Number(absolute - era.Start + 1) + " 年";
    }

    /// <summary>生成时间点或跨时代时间段的完整日期说明。</summary>
    public string Dates(TimelineEntry e) => e.Kind == "point" ? Year(e.Start) + " · " + EraYear(e.Start) : Year(e.Start) + " — " + Year(e.End) + "\n" + (e.Kind == "era" ? "持续 " + Number(e.End - e.Start) + " 年 · 起始为第 1.00 年" : EraYear(e.Start) + " → " + EraYear(e.End));

    /// <summary>验证并修改条目日期，时代交叠或反向区间不会破坏原数据。</summary>
    public void SetDates(TimelineEntry entry, double start, double end)
    {
        if (entry.Kind == "point") end = start;
        if (!Finite(start) || !Finite(end) || (entry.Kind != "point" && end <= start)) throw new InvalidDataException("结束年份必须晚于开始年份，日期范围为正负十亿故事年。");
        if (entry.Kind == "era" && Entries.Any(e => e != entry && e.Kind == "era" && e.Start < end && e.End > start)) throw new InvalidDataException("时代时间范围不能重叠，请先调整相邻时代。");
        entry.Start = start; entry.End = end;
    }
}
