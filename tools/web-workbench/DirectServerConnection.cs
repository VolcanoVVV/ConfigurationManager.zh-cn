using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ConfigurationManagerZhCn;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal sealed class DirectServerConnection
{
    private const string Prefix = "/simpletranslator/v1/";
    private static readonly HttpClient Http = CreateClient(false);
    private static readonly HttpClient LocalHttps = CreateClient(true);

    private readonly Uri _address;
    private readonly string _adminKey;
    private readonly HttpClient _http;
    internal string Id { get; }
    internal string Address => _address.GetLeftPart(UriPartial.Authority);
    internal bool Fika { get; }
    internal bool CanReview { get; private set; }
    // The address-based Id is stable for draft recovery. A decision must also match
    // the currently verified connection, even after reconnecting to the same address.
    internal string ReviewSession { get; } = Guid.NewGuid().ToString("N");
    internal WebWorkbenchFiles Files { get; }
    internal JObject Snapshot { get; set; }
    private bool _supportsIndex, _needsCatalog;
    private readonly SourceIndexWatch _index = new();

    internal JObject IndexInfo()
    {
        lock (_index)
        {
            if (!_supportsIndex) return null;
            var status = _index.Status?.ToJson() ?? new JObject();
            status["blocked"] = _index.Blocked || _needsCatalog;
            status["waiting"] = _index.Waiting;
            status["message"] = _needsCatalog && !_index.Blocked
                ? "目录已变化，请刷新并核对原文后再提交。" : _index.Message;
            return status;
        }
    }

    private void ObserveIndex(SourceIndexStatus status)
    {
        lock (_index)
        {
            _index.Observe(status, DateTime.UtcNow);
            _needsCatalog |= _index.Blocked;
        }
    }

    internal void RequireSource()
    {
        var status = IndexInfo();
        if ((bool?)status?["blocked"] == true) throw new InputError((string)status["message"]);
    }

    // The loopback host serializes these checks with explicit refreshes, approvals and paid tasks.
    internal async Task<JObject> PollIndexAsync(string session, CancellationToken token)
    {
        lock (_index)
        {
            var now = DateTime.UtcNow;
            if (session != ReviewSession || !_supportsIndex || _index.Expired(now) || !_index.Due(now)) return null;
        }
        try
        {
            var access = await RequestAsync("workbench/access", new JObject(), token);
            if ((bool?)access["ok"] != true || (bool?)access["isAdmin"] != true)
            {
                lock (_index) _needsCatalog = true;
                throw new InputError("服务端管理员授权已变化，请重新连接。");
            }
            var status = SourceIndexStatus.Read(access, true);
            if (status?.Scanning == true || status?.Ready == false)
            {
                ObserveIndex(status);
                return null;
            }
            return await FetchSnapshotAsync(token);
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            lock (_index) _index.Stop();
            throw;
        }
    }

    private DirectServerConnection(Uri address, string adminKey, string plugins, bool trustLocalCertificate, bool fika = false)
    {
        _address = address;
        _adminKey = adminKey;
        _http = trustLocalCertificate ? LocalHttps : Http;
        Fika = fika;
        Id = Digest(Address)[..32];
        Files = plugins == null ? null : new WebWorkbenchFiles(plugins, Id);
    }

    internal static async Task<(bool Fika, bool NeedsKey)> ProbeAsync(string address, bool trustLocalCertificate, CancellationToken token)
    {
        var uri = ParseAddress(address, trustLocalCertificate);
        var probe = new DirectServerConnection(uri, null, null, trustLocalCertificate);
        var fika = await probe.ReadFikaAsync(token);
        return (fika, fika || !LocalSptAdmin.IsLoopback(uri));
    }

    internal static async Task<DirectServerConnection> OpenAsync(string address, string adminKey, string plugins, bool trustLocalCertificate, CancellationToken token)
    {
        var uri = ParseAddress(address, trustLocalCertificate);
        var probe = new DirectServerConnection(uri, null, null, trustLocalCertificate);
        var fika = await probe.ReadFikaAsync(token);
        if (string.IsNullOrWhiteSpace(adminKey))
        {
            if (fika) throw new InputError("服务端启用了 Fika 或未明确报告联机状态，请填写服务端管理员密钥。");
            if (!LocalSptAdmin.IsLoopback(uri)) throw new InputError("远程服务端需要管理员密钥。");
            adminKey = LocalSptAdmin.ReadKey(uri);
            if (adminKey == null)
                throw new InputError("无法从本机 SPT 进程读取管理员凭据。请确认 SPT 已启动，并用有权限读取其模组目录的 Windows 账户打开工作台。");
        }
        var connection = new DirectServerConnection(uri, adminKey, plugins, trustLocalCertificate, fika);
        var access = await connection.RequestAsync("workbench/access", new JObject(), token);
        if ((bool?)access["ok"] != true || (bool?)access["isAdmin"] != true)
            throw new InputError("服务端管理员密钥未通过验证。");
        connection.CanReview = probe.CanReview;
        connection._supportsIndex = probe._supportsIndex;
        connection.ObserveIndex(SourceIndexStatus.Read(access, connection._supportsIndex));
        if (!connection._index.Blocked) connection.Snapshot = await connection.FetchSnapshotAsync(token);
        return connection;
    }

    private static Uri ParseAddress(string address, bool trustLocalCertificate)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.UserInfo.Length != 0 ||
            uri.AbsolutePath != "/" || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
            throw new InputError("请输入服务端根地址。本机可用 HTTP，远程连接需要有效证书的 HTTPS。");
        if (trustLocalCertificate && (!LocalSptAdmin.IsLoopback(uri) || uri.Scheme != Uri.UriSchemeHttps))
            throw new InputError("本机证书选项仅适用于 HTTPS 的 localhost、127.0.0.1 或 [::1] 地址。");
        return LocalSptAdmin.NormalizeLocalhost(uri);
    }

    private async Task<bool> ReadFikaAsync(CancellationToken token)
    {
        var capabilities = await RequestAsync("capabilities", null, token);
        var features = (capabilities["features"] as JArray)?.Values<string>().ToHashSet(StringComparer.Ordinal);
        if ((string)capabilities["service"] != "SimpleTranslatorCS" || (bool?)capabilities["enabled"] != true ||
            features == null || !new[] { "admin-access", "catalog", "save-batch" }.All(features.Contains))
            throw new InputError("此服务器未提供兼容的 SimpleTranslatorCS 管理接口。");
        CanReview = features.Contains("contribution-review");
        _supportsIndex = features.Contains(SourceIndexStatus.Feature);
        return capabilities["fikaDetected"]?.Type != JTokenType.Boolean || (bool)capabilities["fikaDetected"];
    }

    internal async Task<JObject> FetchSnapshotAsync(CancellationToken token)
    {
        var catalog = await RequestAsync("workbench/catalog", new JObject(), token);
        var status = SourceIndexStatus.Read(catalog, _supportsIndex);
        if (status?.Ready == false)
        {
            ObserveIndex(status);
            return null;
        }
        var revision = (string)catalog["revision"];
        if (revision == null || revision.Length != 64 || !revision.All(Uri.IsHexDigit) || catalog["entries"] is not JArray entries)
            throw new InputError("服务端目录格式无效，请检查 SimpleTranslatorCS 版本。");
        token.ThrowIfCancellationRequested();
        ObserveIndex(status);
        lock (_index) _needsCatalog = false;
        if ((string)Snapshot?["serverRevision"] == revision) return Snapshot;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var rows = new JArray();
        foreach (var entry in entries.OfType<JObject>())
        {
            var id = (string)entry["id"];
            var group = (string)entry["sourceGroup"];
            var source = (string)entry["english"];
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(group) || string.IsNullOrWhiteSpace(source) ||
                id.Length > 256 || group.Length > 256 || source.Length > 4000 || !keys.Add(id))
                continue;
            rows.Add(new JObject
            {
                ["id"] = id, ["group"] = group, ["source"] = source, ["name"] = (string)entry["sourceGroupName"] ?? group,
                ["manualOnly"] = (bool?)entry["manualOnly"] == true, ["gameDomain"] = entry["domain"], ["context"] = (string)entry["domain"] + " · " + id, ["field"] = (string)entry["field"] ?? "text"
            });
        }
        return new JObject
        {
            ["revision"] = Digest(Id + ":" + revision)[..32], ["serverRevision"] = revision, ["connection"] = Id,
            ["direct"] = true, ["capturedAt"] = (string)catalog["generatedAt"], ["rows"] = rows
        };
    }

    internal async Task<JObject> PendingAsync(int page, CancellationToken token)
    {
        var response = await RequestAsync("workbench/contribution-pending", new JObject { ["page"] = page }, token);
        if ((bool?)response["ok"] != true || response["entries"] is not JArray entries || entries.Count > 200)
            throw new InputError("未收到有效的待审列表。请更新 SimpleTranslatorCS 后重试。");
        var rows = new JArray();
        foreach (var entry in entries)
        {
            if (entry is not JObject row || !Guid.TryParseExact((string)row["submissionId"], "N", out _) ||
                row["source"]?.Type != JTokenType.String || row["translation"]?.Type != JTokenType.String ||
                row["stale"]?.Type != JTokenType.Boolean) throw new InputError("待审词条格式不正确。");
            rows.Add(new JObject { ["submissionId"] = row["submissionId"], ["id"] = row["id"],
                ["source"] = row["source"], ["translation"] = row["translation"], ["player"] = row["player"],
                ["mode"] = row["mode"], ["stale"] = row["stale"], ["submittedAt"] = row["submittedAt"] });
        }
        return new JObject { ["entries"] = rows, ["page"] = (int?)response["page"] ?? 1,
            ["pages"] = (int?)response["pages"] ?? 1, ["total"] = (int?)response["total"] ?? rows.Count };
    }

    internal async Task<JObject> DecideAsync(string id, bool approve, string translation, CancellationToken token)
    {
        if (!Guid.TryParseExact(id, "N", out _) || (approve && string.IsNullOrWhiteSpace(translation)))
            throw new InputError("请选择待审投稿并核对译文。");
        if (approve) RequireSource();
        var receipt = await RequestAsync("workbench/contribution-decision", new JObject
        {
            ["submissionId"] = id, ["approve"] = approve, ["translation"] = approve ? translation : ""
        }, token);
        if ((bool?)receipt["ok"] != true || (bool?)receipt["approved"] != approve ||
            (int?)receipt["saved"] != (approve ? 1 : 0) ||
            (receipt["submissionId"] != null && (string)receipt["submissionId"] != id))
            throw new InputError("审核回执不完整，请先刷新待审列表核对结果。");
        return new JObject { ["submissionId"] = id, ["approved"] = approve,
            ["restartRequired"] = (bool?)receipt["restartRequired"] == true, ["liveApplied"] = (bool?)receipt["liveApplied"] == true };
    }

    internal async Task<JObject> PublishAsync(string revision, string layer, JArray edits, CancellationToken token)
    {
        RequireSource();
        var result = await RequestAsync("workbench/save", new JObject
        {
            ["mode"] = layer, ["revision"] = revision, ["combineSources"] = layer == "ai",
            ["entries"] = new JArray(edits.OfType<JObject>().Select(edit =>
            {
                var entry = new JObject { ["id"] = edit["id"], ["source"] = edit["source"], ["translation"] = edit["text"] };
                if (layer == "ai" && (string)edit["source"] == (string)edit["text"]) entry["keepOriginal"] = true;
                return entry;
            }))
        }, token);
        if ((bool?)result["ok"] != true || (int?)result["saved"] != edits.Count)
            throw new InputError("没有收到完整保存回执。请先刷新可翻译文本，核对哪些译文已保存。");
        return result;
    }

    private async Task<JObject> RequestAsync(string endpoint, JObject body, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, new Uri(_address, Prefix + endpoint));
        if (body != null)
        {
            body["adminKey"] = _adminKey;
            var bytes = Encoding.UTF8.GetBytes(body.ToString(Formatting.None));
            using var payload = new MemoryStream();
            using (var compressed = new ZLibStream(payload, CompressionLevel.Fastest, leaveOpen: true))
                compressed.Write(bytes);
            request.Content = new ByteArrayContent(payload.ToArray());
        }
        try
        {
            using var response = await _http.SendAsync(request, limit.Token);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new InputError("服务端拒绝管理员访问，请检查密钥和权限。");
            if (endpoint == "capabilities" && response.StatusCode == HttpStatusCode.NotFound)
                throw new InputError("已连接到该地址，但未找到 SimpleTranslatorCS。请检查服务端是否安装并成功加载了匹配版本。");
            if (!response.IsSuccessStatusCode) throw new InputError("无法访问 SimpleTranslatorCS 管理接口（HTTP " + (int)response.StatusCode + "）。");
            var bytes = await response.Content.ReadAsByteArrayAsync(limit.Token);
            using var buffer = new MemoryStream(bytes);
            // SPT may return zlib without an HTTP Content-Encoding header.
            using Stream source = bytes is [0x78, _, ..] && ((bytes[0] << 8) + bytes[1]) % 31 == 0
                ? new ZLibStream(buffer, CompressionMode.Decompress) : buffer;
            using var output = new MemoryStream();
            var chunk = new byte[64 * 1024];
            int read;
            while ((read = await source.ReadAsync(chunk, limit.Token)) != 0)
            {
                if (output.Length + read > WebWorkbenchFiles.MaxSnapshotBytes)
                    throw new InputError("服务端目录超过工作台可读取的大小。");
                output.Write(chunk, 0, read);
            }
            output.Position = 0;
            using var reader = new StreamReader(output, new UTF8Encoding(false, true));
            using var json = new JsonTextReader(reader) { MaxDepth = 24, DateParseHandling = DateParseHandling.None };
            var value = JObject.Load(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (json.Read()) throw new InputError("服务端回复包含多余内容。");
            if ((bool?)value["ok"] == false)
            {
                if (_supportsIndex && (bool?)value["unauthorized"] != true && (bool?)value["rateLimited"] != true)
                {
                    if ((bool?)value["conflict"] == true && endpoint == "workbench/save")
                    {
                        lock (_index) _needsCatalog = true;
                    }
                    else if (value["indexPending"]?.Type == JTokenType.Boolean &&
                        SourceIndexStatus.Read(value, true) is { Ready: false } unavailable)
                    {
                        if (endpoint == "workbench/catalog") return value;
                        ObserveIndex(unavailable);
                        throw new InputError(unavailable.Message + " 本次操作未提交。");
                    }
                }
                throw new InputError((bool?)value["conflict"] == true ? "服务端原文或译文已变化，整批未发布。请重新拉取原文。"
                    : (bool?)value["unauthorized"] == true ? "服务端管理员授权失败，请重新连接。"
                    : (bool?)value["rateLimited"] == true ? "服务端请求过于频繁，请稍后重试。"
                    : "服务端拒绝了这次操作，请核对原文、译文格式和服务端日志。");
            }
            return value;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InputError("服务端没有及时回应。若正在发布，请先刷新目录核对结果。");
        }
        catch (HttpRequestException error)
        {
            throw new InputError(error.HttpRequestError switch
            {
                HttpRequestError.SecureConnectionError => "HTTPS 握手失败。远程连接请使用与地址匹配的可信证书，本机 SPT 可使用本机证书选项。",
                HttpRequestError.NameResolutionError => "无法解析服务端名称，请检查地址或使用服主提供的域名。",
                _ => "无法连接服务端。请确认 SPT 已启动，并检查地址和端口。"
            });
        }
    }

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static HttpClient CreateClient(bool trustLocalCertificate)
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            AutomaticDecompression = DecompressionMethods.All
        };
        if (trustLocalCertificate)
            handler.ServerCertificateCustomValidationCallback = (request, certificate, _, _) =>
                LocalSptAdmin.IsLoopback(request.RequestUri) && certificate != null;
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = WebWorkbenchFiles.MaxSnapshotBytes };
    }
}
