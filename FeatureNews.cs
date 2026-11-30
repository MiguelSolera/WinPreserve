using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class FeatureNews : IDisposable
{
    public const string RemovedUrl = "https://learn.microsoft.com/en-us/windows/whats-new/removed-features";
    public const string DeprecatedUrl = "https://learn.microsoft.com/en-us/windows/whats-new/deprecated-features";
    private static readonly string[] Sources = { RemovedUrl, DeprecatedUrl };
    private readonly HttpClient client;
    private readonly string cache;
    private readonly CancellationTokenSource closing = new CancellationTokenSource();
    private readonly Dictionary<string, Record> records;

    public sealed class Record
    {
        public string Digest { get; set; }
        public string ETag { get; set; }
        public string LastModified { get; set; }
        public DateTime? ChangedAt { get; set; }
    }

    public sealed class Result
    {
        public int Successful;
        public DateTime? LastChange;
    }

    public FeatureNews(HttpMessageHandler transport, string cache)
    {
        this.cache = cache;
        records = ReadCache(cache);
        client = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
    }

    public async Task<Result> CheckAsync()
    {
        var token = closing.Token;
        var updates = await Task.WhenAll(Sources.Select(url => CheckSource(url, token))).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        int successful = 0;
        for (int i = 0; i < updates.Length; i++)
        {
            if (updates[i] == null)
                continue;
            records[Sources[i]] = updates[i];
            successful++;
        }
        if (successful > 0)
            SaveCache();
        return new Result
        {
            Successful = successful,
            LastChange = records.Values.Select(value => value.ChangedAt).DefaultIfEmpty(null).Max()
        };
    }

    private async Task<Record> CheckSource(string url, CancellationToken token)
    {
        try
        {
            Record before;
            records.TryGetValue(url, out before);
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.AcceptLanguage.ParseAdd("en-US");
                EntityTagHeaderValue tag;
                DateTimeOffset modified;
                if (before != null && EntityTagHeaderValue.TryParse(before.ETag, out tag))
                    request.Headers.IfNoneMatch.Add(tag);
                if (before != null && DateTimeOffset.TryParse(before.LastModified, out modified))
                    request.Headers.IfModifiedSince = modified;
                using (var response = await client.SendAsync(request, token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotModified)
                        return before;
                    response.EnsureSuccessStatusCode();
                    string digest = ArticleDigest(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                    if (digest == null)
                        return null;
                    return new Record
                    {
                        Digest = digest,
                        ETag = response.Headers.ETag == null ? null : response.Headers.ETag.ToString(),
                        LastModified = response.Content.Headers.LastModified.HasValue ?
                            response.Content.Headers.LastModified.Value.ToString("r", System.Globalization.CultureInfo.InvariantCulture) : null,
                        ChangedAt = before != null && before.Digest != digest ? DateTime.UtcNow : before == null ? null : before.ChangedAt
                    };
                }
            }
        }
        catch (HttpRequestException) { return null; }
        catch (OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return null;
        }
    }

    internal static string ArticleDigest(string html)
    {
        var main = Regex.Match(html, @"<main\b[^>]*>(.*?)</main\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        if (!main.Success)
            return null;
        string article = Regex.Replace(main.Groups[1].Value, @"<!--.*?-->|<(script|style)\b[^>]*>.*?</\1\s*>",
            " ", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        string text = WebUtility.HtmlDecode(Regex.Replace(article, "<[^>]+>", " "));
        text = Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Length == 0)
            return null;
        using (var hash = SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(text)));
    }

    private static Dictionary<string, Record> ReadCache(string path)
    {
        try
        {
            var saved = new JavaScriptSerializer().Deserialize<Dictionary<string, Record>>(File.ReadAllText(path));
            if (saved != null)
                return saved.Where(item => Sources.Contains(item.Key) && item.Value != null &&
                    !string.IsNullOrEmpty(item.Value.Digest)).ToDictionary(item => item.Key, item => item.Value);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return new Dictionary<string, Record>();
    }

    private void SaveCache()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cache));
            string json = new JavaScriptSerializer().Serialize(records);
            if (!File.Exists(cache) || File.ReadAllText(cache) != json)
                File.WriteAllText(cache, json);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        closing.Cancel();
        client.Dispose();
        closing.Dispose();
    }
}
