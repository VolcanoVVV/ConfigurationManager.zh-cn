using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ConfigurationManagerZhCn
{
    // Clipboard-only exchange: the website never receives API credentials, paths, or the administrator secret.
    internal sealed class TranslationExchange
    {
        internal readonly List<TranslationWorkItem> Local = new List<TranslationWorkItem>();
        internal readonly List<ServerWorkbenchEntry> Server = new List<ServerWorkbenchEntry>();
        internal string Revision;
        internal bool PlayerOnly;
        internal int Generation;
        private string _submittedContent, _submissionId, _promptRevision;

        // Keep the exported JSON keys stable when the user accepts a newer catalog.
        internal bool MatchesCatalog(ServerWorkbenchSnapshot snapshot, IEnumerable<string> ids)
        {
            if (snapshot == null) return false;
            var selected = new HashSet<string>(ids, StringComparer.Ordinal);
            var originals = Server.Where(e => selected.Contains(e.Id)).ToDictionary(e => e.Id, StringComparer.Ordinal);
            if (originals.Count != selected.Count || selected.Count == 0) return false;
            foreach (var row in snapshot.Entries)
            {
                if (!originals.TryGetValue(row.Id, out var old)) continue;
                if (old.English != row.English || old.SourceGroup != row.SourceGroup || old.Domain != row.Domain) return false;
                if (selected.Remove(row.Id) && selected.Count == 0) return true;
            }
            return false;
        }

        internal void AcceptRevision(string revision)
        {
            if (_promptRevision == null) _promptRevision = Revision;
            Revision = revision;
        }

        internal string SubmissionFor(JArray entries)
        {
            var content = TranslationSafety.Hash(new JArray(Revision, entries).ToString(Newtonsoft.Json.Formatting.None));
            if (_submittedContent != content)
            {
                _submittedContent = content;
                _submissionId = Guid.NewGuid().ToString("N");
            }
            return _submissionId;
        }
        private IList<TranslationWorkItem> Items() =>
            Server.Count == 0 ? Local : Server.Select(entry => new TranslationWorkItem
            {
                Id = entry.Id, Kind = "ServerGameText", GameDomain = entry.Domain, PluginName = entry.SourceGroupName,
                Field = entry.Id.Contains(" ") ? entry.Id.Substring(entry.Id.LastIndexOf(' ') + 1) : "text",
                Source = entry.English
            }).ToList();

        internal string Prompt()
        {
            var items = Items();
            if (items.Count == 0) throw new InvalidOperationException("当前范围没有待译文本。");
            var ids = TranslationSafety.ExchangeIds(items, Server.Count > 0, _promptRevision ?? Revision);
            return TranslationSafety.ExchangePrompt(items, Server.Count > 0, ClientGlossary.Load(), ids);
        }
        internal Dictionary<string, string> Parse(string json, bool keepOriginal)
        {
            if (json == null || json.Length > 500000) throw new InvalidOperationException("回填 JSON 超过 500000 字符。");
            var data = TranslationSafety.ReadResponse(json, out var duplicates);
            if (duplicates.Count > 0) throw new InvalidOperationException("回填包含重复 ID。");
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var ids = TranslationSafety.ExchangeIds(Items(), Server.Count > 0, _promptRevision ?? Revision);
            var indices = Enumerable.Range(0, ids.Length).ToDictionary(i => ids[i], StringComparer.Ordinal);
            foreach (var property in data)
            {
                if (!indices.TryGetValue(property.Key, out var index) || property.Value.Type != JTokenType.String)
                    throw new InvalidOperationException("回填 ID 与本批不符或译文不是文本，请核对本次导出的提示词。");
                var text = (string)property.Value;
                if (Local.Count > 0)
                    text = TranslationSafety.Validate(TranslationSafety.PreserveOuterFormatting(Local[index].Source, text), Local[index], keepOriginal);
                else text = TranslationSafety.Validate(text, TranslationWorkItem.ForServerText(Server[index].Id, Server[index].English, Server[index].Id), keepOriginal);
                result[Server.Count > 0 ? Server[index].Id : Local[index].Id] = text;
            }
            if (result.Count == 0) throw new InvalidOperationException("回填没有译文。");
            return result;
        }
    }
}
