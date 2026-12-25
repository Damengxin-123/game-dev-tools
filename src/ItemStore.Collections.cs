using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace GameDevTools;

/// <summary>物品集合是可打开的配置文件，内部物品仍使用全库稳定标识维持引用。</summary>
public sealed partial class ItemStore
{
    /// <summary>读取所有物品集合，包含尚未添加物品的空集合。</summary>
    public IEnumerable<JsonObject> Collections => Array(Database, "collections").OfType<JsonObject>();
    /// <summary>读取指定类型的集合。</summary>
    public IEnumerable<JsonObject> CollectionsOf(string kind) => Collections.Where(c => Text(c, "kind", "items") == kind);
    /// <summary>按稳定标识读取集合。</summary>
    public JsonObject? FindCollection(string id) => Collections.FirstOrDefault(c => Text(c, "id") == id);
    /// <summary>读取集合中的平面物品列表。</summary>
    public IEnumerable<JsonObject> CollectionItems(string id) => FindCollection(id) is { } collection ? Rows(Text(collection, "kind", "items")).Where(r => Text(r, "collectionId") == id) : Enumerable.Empty<JsonObject>();
    /// <summary>在内存中兼容旧数据，旧物品按原分类归组，不修改标识或立即改写旧文件。</summary>
    private static void EnsureCollections(JsonObject db)
    {
        // 旧资料在内存补齐新功能，保存时才持久化，不改动已有记录。
        if (!db.ContainsKey("interactables"))
        {
            db["interactables"] = new JsonArray();
            db["categories"]!["interactables"] = new JsonArray("可交互单位");
        }
        if (db["collections"] == null) db["collections"] = new JsonArray();
        foreach (var collection in Objects(db, "collections")) if (!collection.ContainsKey("kind")) collection["kind"] = "items";
        foreach (string kind in Kinds)
            foreach (var row in Objects(db, kind).Where(r => !r.ContainsKey("collectionId")))
                row["collectionId"] = DefaultCollection(db, Text(row, "category"), kind);
    }
    /// <summary>为没有指定集合的旧接口写入查找或创建对应类型的集合。</summary>
    private static string DefaultCollection(JsonObject db, string category, string kind)
    {
        var collections = Array(db, "collections");
        var found = collections.OfType<JsonObject>().FirstOrDefault(c => Text(c, "kind", "items") == kind && Text(c, "category") == category);
        if (found != null) return Text(found, "id");
        string id = "legacy:" + kind + ":" + category, name = category.StartsWith("物品.") ? category[3..] : category;
        if (id.Length > 240 || collections.Any(c => Text(c, "id") == id)) id = Guid.NewGuid().ToString();
        string candidate = name; int suffix = 2;
        while (collections.Any(c => Text(c, "kind", "items") == kind && Text(c, "name") == candidate)) candidate = name + " " + suffix++;
        collections.Add(new JsonObject { ["id"] = id, ["kind"] = kind, ["name"] = candidate, ["category"] = category });
        return id;
    }
    /// <summary>验证集合名称、类型与物品归属，旧版无集合数据仍可独立验证。</summary>
    private static void ValidateCollections(JsonObject db)
    {
        if (!db.ContainsKey("collections")) return;
        var ids = new Dictionary<string, string>(); var names = new HashSet<string>();
        foreach (var row in Objects(db, "collections"))
        {
            string kind = Text(row, "kind", "items"); Require(Kinds.Contains(kind), "集合类型无效。");
            var categories = Array(db["categories"]!, kind).Select(n => n!.GetValue<string>()).ToArray();
            Require(ids.TryAdd(String(row, "id"), kind), "集合标识重复。");
            Require(names.Add(kind + "\n" + String(row, "name")), "同类型集合名称重复。");
            string category = String(row, "category");
            Require(categories.Contains(category) && (kind != "items" || category is not ("物品" or "物品.装备")), "物品集合需要有效的具体类型。");
        }
        foreach (var row in Objects(db, "collections"))
        {
            string icon = Text(row, "defaultIconCollectionId");
            Require(icon == "" || ids.GetValueOrDefault(icon) == "assets", "默认图标集合不存在，或仍被其他集合使用。");
        }
        foreach (string kind in Kinds.Where(k => k != "interactables" || db.ContainsKey(k)))
            foreach (var row in Objects(db, kind).Where(r => r.ContainsKey("collectionId")))
                Require(ids.GetValueOrDefault(String(row, "collectionId")) == kind, "成员所属集合不存在或类型不匹配。");
    }
    /// <summary>原子创建空集合，集合保存后可以逐条添加物品。</summary>
    public string CreateCollection(string name, string category, string kind = "items", string defaultIconCollectionId = "")
    {
        var next = (JsonObject)Database.DeepClone(); string id = Guid.NewGuid().ToString();
        Array(next, "collections").Add(new JsonObject { ["id"] = id, ["kind"] = kind, ["name"] = name.Trim(), ["category"] = category, ["defaultIconCollectionId"] = defaultIconCollectionId });
        Commit(next); return id;
    }
    /// <summary>集合改名不改变成员及其稳定引用。</summary>
    public void RenameCollection(string id, string name) => ConfigureCollection(id, name, null);
    /// <summary>修改名称和默认图标集合，未提供的设置保持原值。</summary>
    public void ConfigureCollection(string id, string name, string? defaultIconCollectionId)
    {
        var next = (JsonObject)Database.DeepClone();
        var row = Array(next, "collections").FirstOrDefault(c => Text(c, "id") == id) ?? throw new InvalidOperationException("物品集合不存在。");
        row["name"] = name.Trim(); if (defaultIconCollectionId != null) row["defaultIconCollectionId"] = defaultIconCollectionId; Commit(next);
    }
    /// <summary>复制集合与全部成员，同时重新映射集合内部的配方引用。</summary>
    public string DuplicateCollection(string id)
    {
        var source = FindCollection(id) ?? throw new InvalidOperationException("物品集合不存在。");
        string kind = Text(source, "kind", "items");
        var next = (JsonObject)Database.DeepClone(); var collection = (JsonObject)source.DeepClone(); string created = Guid.NewGuid().ToString();
        string name = Text(source, "name") + " 副本", candidate = name; int suffix = 2;
        while (CollectionsOf(kind).Any(c => Text(c, "name") == candidate)) candidate = name + " " + suffix++;
        collection["id"] = created; collection["name"] = candidate; Array(next, "collections").Add(collection);
        var members = CollectionItems(id).ToArray(); var ids = members.ToDictionary(r => Text(r, "id"), _ => Guid.NewGuid().ToString());
        foreach (var member in members)
        {
            var row = (JsonObject)member.DeepClone(); row["id"] = ids[Text(member, "id")]; row["collectionId"] = created;
            if (kind == "items") foreach (var part in Array(row, "recipe")) if (ids.TryGetValue(Text(part, "itemId"), out string? mapped)) part!["itemId"] = mapped;
            Array(next, kind).Add(row);
        }
        Commit(next); return created;
    }
    /// <summary>整体删除集合及成员；外部配方引用成员时完整校验拒绝删除。</summary>
    public void DeleteCollection(string id)
    {
        var next = (JsonObject)Database.DeepClone(); var collections = Array(next, "collections");
        var row = collections.FirstOrDefault(c => Text(c, "id") == id) ?? throw new InvalidOperationException("物品集合不存在。");
        var members = Array(next, Text(row, "kind", "items"));
        foreach (var item in members.Where(r => Text(r, "collectionId") == id).ToArray()) members.Remove(item);
        collections.Remove(row); Commit(next);
    }
}
