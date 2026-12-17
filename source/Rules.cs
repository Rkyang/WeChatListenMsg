using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Xml.Linq;

internal enum ConversationType { Unknown, Group, Personal }

internal sealed class Rules
{
    internal sealed class Entry
    {
        internal readonly string Name;
        internal readonly string Signature;
        internal readonly bool Allow;
        internal readonly DateTime CreatedAt;
        internal readonly string WeChatId;
        internal readonly string AutoTitle;
        internal readonly string TitleImage;
        internal readonly ConversationType DetectedType;
        internal readonly ConversationType? TypeOverride;
        internal ConversationType Type { get { return TypeOverride ?? DetectedType; } }

        internal Entry(string name, string signature, bool allow, DateTime createdAt,
            string weChatId, string autoTitle, string titleImage,
            ConversationType detectedType = ConversationType.Unknown, ConversationType? typeOverride = null)
        {
            Name = name;
            Signature = signature;
            Allow = allow;
            CreatedAt = createdAt;
            WeChatId = weChatId ?? string.Empty;
            AutoTitle = autoTitle ?? string.Empty;
            TitleImage = titleImage ?? string.Empty;
            DetectedType = detectedType;
            TypeOverride = typeOverride;
        }
    }

    internal sealed class WeChat
    {
        internal readonly string Id;
        internal string Remark;
        internal bool Manual;

        internal WeChat(string id, string remark, bool manual = false)
        {
            Id = id;
            Remark = remark ?? string.Empty;
            Manual = manual;
        }
    }

    private readonly string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "listenMsg.rules.xml");
    internal bool Strict = true;
    internal bool SendWithControl;
    internal readonly List<Entry> Entries = new List<Entry>();
    internal readonly List<WeChat> WeChats = new List<WeChat>();

    internal void Load()
    {
        if (!File.Exists(path)) return;
        var root = XDocument.Load(path).Root;
        if (root == null || root.Name != "rules") throw new InvalidDataException("名单配置格式有误。");
        Strict = !string.Equals((string)root.Attribute("strict"), "false", StringComparison.Ordinal);
        SendWithControl = (string)root.Attribute("sendShortcut") == "Ctrl+Enter";
        foreach (var item in root.Elements("chat"))
        {
            string name = (string)item.Attribute("name");
            string signature = (string)item.Attribute("signature");
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(signature))
            {
                DateTime created;
                string createdValue = (string)item.Attribute("created");
                if (!DateTime.TryParseExact(createdValue, "yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out created))
                    created = DateTime.MinValue;
                Entries.Add(new Entry(name, signature, (string)item.Attribute("allow") == "true",
                    created, (string)item.Attribute("wechat"), (string)item.Attribute("title"),
                    (string)item.Attribute("preview"),
                    (string)item.Attribute("detectedType") == "Group" ? ConversationType.Group : ConversationType.Unknown,
                    ParseTypeOverride((string)item.Attribute("typeOverride"))));
            }
        }
        foreach (var item in root.Elements("wechat"))
        {
            string id = (string)item.Attribute("id");
            if (!string.IsNullOrWhiteSpace(id) && GetWeChat(id) == null)
                WeChats.Add(new WeChat(id, (string)item.Attribute("remark"), (bool?)item.Attribute("manual") ?? false));
        }
    }

    private static ConversationType? ParseTypeOverride(string value)
    {
        if (value == "Group") return ConversationType.Group;
        if (value == "Personal") return ConversationType.Personal;
        return null;
    }

    internal Entry Find(string signature, string weChatId)
    {
        return Entries.FirstOrDefault(entry => entry.Signature == signature && entry.WeChatId == weChatId)
            ?? Entries.FirstOrDefault(entry => entry.Signature == signature && string.IsNullOrEmpty(entry.WeChatId));
    }

    internal bool ShouldConfirm(string signature, string weChatId)
    {
        Entry entry = Find(signature, weChatId);
        return entry == null ? Strict : !entry.Allow;
    }

    internal Entry FindRecognized(string signature, string title, string weChatId)
    {
        if (string.IsNullOrEmpty(weChatId)) return null;
        var exact = Entries.FirstOrDefault(entry => entry.WeChatId == weChatId && entry.Signature == signature);
        // A matching signature is the strongest local conversation check. Do not
        // let a changed OCR string turn an exact white-list entry into a prompt.
        if (exact != null) return exact;
        var legacy = Find(signature, weChatId);
        if (legacy != null && !legacy.Allow) return legacy;
        if (string.IsNullOrEmpty(title)) return null;
        var matching = Entries.Where(entry => entry.WeChatId == weChatId
            && string.Equals(entry.AutoTitle, title, StringComparison.Ordinal)).Take(3).ToList();
        if (matching.Count == 1)
        {
            var match = matching[0];
            if (!match.Allow || match.Signature == signature) return match;
        }
        // Historic white-list entries may contain toolbar images instead of titles.
        return null;
    }

    internal bool RequiresConfirmation(string signature, string title, string weChatId, Entry match)
    {
        if (string.IsNullOrEmpty(weChatId)) return true;
        if (match != null) return !match.Allow;
        return Strict || string.IsNullOrEmpty(title) || Find(signature, weChatId) != null
            || Entries.Any(entry => entry.WeChatId == weChatId && entry.AutoTitle == title);
    }

    internal WeChat GetWeChat(string id)
    {
        return WeChats.FirstOrDefault(item => item.Id == id);
    }

    internal IEnumerable<WeChat> AccountChoices()
    {
        var referenced = new HashSet<string>(Entries.Select(item => item.WeChatId)
            .Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
        return WeChats.Where(item => item.Manual || !string.IsNullOrWhiteSpace(item.Remark) || referenced.Contains(item.Id))
            .Concat(referenced.Where(id => GetWeChat(id) == null).Select(id => new WeChat(id, "")));
    }

    internal void Save()
    {
        var root = new XElement("rules", new XAttribute("strict", Strict),
            new XAttribute("sendShortcut", SendWithControl ? "Ctrl+Enter" : "Enter"),
            Entries.Select(item => new XElement("chat", new XAttribute("name", item.Name),
                new XAttribute("signature", item.Signature), new XAttribute("allow", item.Allow),
                new XAttribute("created", item.CreatedAt == DateTime.MinValue ? "legacy" : item.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                new XAttribute("wechat", item.WeChatId),
                new XAttribute("title", item.AutoTitle),
                new XAttribute("preview", item.TitleImage),
                new XAttribute("detectedType", item.DetectedType),
                item.TypeOverride.HasValue ? new XAttribute("typeOverride", item.TypeOverride.Value) : null)),
            AccountChoices().Select(item => new XElement("wechat",
                new XAttribute("id", item.Id), new XAttribute("remark", item.Remark),
                new XAttribute("manual", item.Manual))));
        string temp = path + ".tmp";
        root.Save(temp);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
