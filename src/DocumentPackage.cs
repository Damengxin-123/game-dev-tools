using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using ICSharpCode.SharpZipLib.Zip;

namespace GameDevTools;

/// <summary>需要在主页面输入密码后才能打开的文档包。</summary>
internal sealed class DocumentPasswordException : IOException
{
    /// <summary>提供不包含密码内容的错误提示。</summary>
    internal DocumentPasswordException() : base("文档已加密，或输入的密码不正确。") { }
}

/// <summary>兼容原有 DaDocH 容器，支持 AES 256 加密、内嵌图片及安全 HTML。</summary>
internal static class DocumentPackage
{
    /// <summary>归档和解压后的总大小限制。</summary>
    private const int MaximumBytes = 64 * 1024 * 1024;
    /// <summary>受支持的内嵌图片格式。</summary>
    private static readonly Regex ImageData = new(@"data:image/(png|jpeg|gif|webp|bmp);base64,([A-Za-z0-9+/=]+)", RegexOptions.Compiled, TimeSpan.FromSeconds(2));
    /// <summary>允许的资源文件名，禁止任意路径和链接。</summary>
    private static readonly Regex ResourceName = new(@"^resources/[a-f0-9]{64}\.(png|jpeg|gif|webp|bmp)$", RegexOptions.Compiled);
    /// <summary>移除可执行 HTML、外部资源和危险样式，保留正文格式。</summary>
    internal static string CleanHtml(string source)
    {
        if (Encoding.UTF8.GetByteCount(source) > MaximumBytes) throw new IOException("文档内容超过 64 MB。");
        var document = new HtmlDocument(); document.LoadHtml(source);
        foreach (var node in document.DocumentNode.Descendants().ToArray())
        {
            if (node.Name is "script" or "style" or "link" or "meta" or "base" or "iframe" or "object" or "embed" or "form" or "input" or "button" or "svg" or "math" or "video" or "audio") { node.Remove(); continue; }
            foreach (var attribute in node.Attributes.ToArray())
            {
                string name = attribute.Name, value = HtmlEntity.DeEntitize(attribute.Value) ?? "";
                if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || name is "srcdoc" or "srcset" or "background" or "contenteditable" || name == "style" && Regex.IsMatch(value, @"url\s*\(|expression|@import|position\s*:\s*(fixed|absolute)", RegexOptions.IgnoreCase)) node.Attributes.Remove(attribute);
                else if (name == "src" && !(node.Name == "img" && ImageData.IsMatch(value) && ImageData.Match(value).Value == value)) node.Attributes.Remove(attribute);
                else if (name == "href" && !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !value.StartsWith('#')) node.Attributes.Remove(attribute);
            }
        }
        return document.DocumentNode.SelectSingleNode("//body")?.InnerHtml ?? document.DocumentNode.InnerHtml;
    }
    /// <summary>将正文和图片封装成兼容包，密码不写入元数据。</summary>
    internal static byte[] Encode(string html, JsonObject metadata, string password)
    {
        var files = new Dictionary<string, byte[]>();
        string body = ImageData.Replace(html, match => {
            byte[] data = Convert.FromBase64String(match.Groups[2].Value); if (data.Length > 12 * 1024 * 1024) throw new IOException("单张图片超过 12 MB。");
            string name = "resources/" + Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant() + "." + match.Groups[1].Value; files[name] = data; return name;
        });
        var manifest = metadata.DeepClone().AsObject(); manifest["format"] = "DaDocH"; manifest["version"] = 1; manifest.Remove("password");
        files["index.html"] = Encoding.UTF8.GetBytes(body); files["document.json"] = Encoding.UTF8.GetBytes(manifest.ToJsonString());
        if (files.Count > 2048 || files.Values.Sum(x => (long)x.Length) > MaximumBytes) throw new IOException("文档资源过多或超过 64 MB。");
        using var memory = new MemoryStream();
        using (var zip = new ZipOutputStream(memory) { IsStreamOwner = false, Password = password.Length == 0 ? null : password })
        {
            zip.SetLevel(0);
            foreach (var (name, bytes) in files) { var entry = new ZipEntry(name) { Size = bytes.Length, IsUnicodeText = true, AESKeySize = password.Length == 0 ? 0 : 256, CompressionMethod = CompressionMethod.Deflated }; zip.PutNextEntry(entry); zip.Write(bytes); zip.CloseEntry(); }
            zip.Finish();
        }
        if (memory.Length > MaximumBytes) throw new IOException("文档包超过 64 MB。"); return memory.ToArray();
    }
    /// <summary>在内存中读取并验证资源，不解包到磁盘。</summary>
    internal static JsonObject Read(string path, string password = "")
    {
        if (new FileInfo(path).Length > MaximumBytes) throw new IOException("文档包超过 64 MB。");
        using var zip = new ZipFile(File.OpenRead(path)); zip.Password = password;
        var files = new Dictionary<string, byte[]>(); long total = 0; bool encrypted = false;
        foreach (ZipEntry entry in zip)
        {
            encrypted |= entry.IsCrypted;
            if (entry.IsCrypted && password.Length == 0) throw new DocumentPasswordException();
            if ((entry.Name != "index.html" && entry.Name != "document.json" && !ResourceName.IsMatch(entry.Name)) || files.ContainsKey(entry.Name) || entry.Size < 0 || (total += entry.Size) > MaximumBytes || files.Count >= 2048) throw new IOException("文档包包含无效资源。");
            try
            {
                using var source = zip.GetInputStream(entry); using var target = new MemoryStream(); var buffer = new byte[81920]; int count;
                while ((count = source.Read(buffer)) > 0) { if (target.Length + count > entry.Size) throw new IOException("文档包资源长度不一致。"); target.Write(buffer, 0, count); }
                if (target.Length != entry.Size) throw new IOException("文档包资源不完整。"); files.Add(entry.Name, target.ToArray());
            }
            catch (ZipException) when (encrypted) { throw new DocumentPasswordException(); }
        }
        if (!files.ContainsKey("document.json") || !files.ContainsKey("index.html")) throw new IOException("文档包缺少正文或元数据。");
        var result = JsonNode.Parse(files["document.json"])!.AsObject();
        if (result["format"]?.GetValue<string>() != "DaDocH" || result["version"]?.GetValue<int>() != 1) throw new IOException("不支持的文档包版本。");
        string html = Encoding.UTF8.GetString(files["index.html"]);
        foreach (var (name, bytes) in files.Where(x => x.Key.StartsWith("resources/"))) html = html.Replace(name, "data:image/" + Path.GetExtension(name)[1..] + ";base64," + Convert.ToBase64String(bytes));
        result["html"] = CleanHtml(html); result["locked"] = encrypted; return result;
    }
}
