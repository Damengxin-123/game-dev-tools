using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace GameDevTools;

/// <summary>关卡复制对象的统一序号命名，兼容旧版叠加的副本名称。</summary>
public static class ObjectNaming
{
    /// <summary>去除连续的旧版副本尾缀与空格分隔的数字尾缀。</summary>
    public static string Stem(string name)
    {
        string stem = Regex.Replace(name.Trim(), @"(?:\s*副本(?:\s+\d+)?)+$", "").TrimEnd();
        stem = Regex.Replace(stem, @"\s+\d+$", "").TrimEnd();
        return stem.Length == 0 ? "对象" : stem;
    }

    /// <summary>使用同一名称系列中的最大序号加一，避免复制副本时叠加后缀。</summary>
    public static string Next(string name, IEnumerable<string> existing)
    {
        string stem = Stem(name); var names = existing.ToHashSet(StringComparer.Ordinal); long maximum = 0;
        string pattern = "^" + Regex.Escape(stem) + @"\s+(\d+)$";
        foreach (string used in names)
        {
            var match = Regex.Match(used, pattern);
            if (match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long number)) maximum = Math.Max(maximum, number);
        }
        if (maximum == long.MaxValue) throw new InvalidOperationException("对象名称的序号已超出范围，请先重命名。");
        return stem + " " + (maximum + 1).ToString(CultureInfo.InvariantCulture);
    }
}
