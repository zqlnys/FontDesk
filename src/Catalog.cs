using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace FontDesk
{
    internal sealed class CatalogFont
    {
        public string Title { get; private set; }
        public string Other { get; private set; }
        public string Monogram { get { return "\uE753"; } }
        public System.Windows.Media.FontFamily Preview { get { return new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); } }
        public readonly string Id, Filename, Design, Hash;
        public readonly int Size;
        public readonly Uri DownloadUri;
        internal CatalogFont(string title, string family, string design, Uri downloadUri, string hash)
        {
            Title = title; Other = family; DownloadUri = downloadUri; Hash = hash;
            Design = String.IsNullOrWhiteSpace(design) ? title : design;
        }
        private CatalogFont(string id, string title, string english, string file, string design, int size, string sha)
        {
            Id = id; Title = title; Other = english; Filename = file; Design = design; Size = size; Hash = sha;
        }
        public static readonly CatalogFont[] Entries = {
            new CatalogFont("zcoolxiaowei", "站酷小薇体", "ZCOOL XiaoWei", "ZCOOLXiaoWei-Regular.ttf", "笔画末端带有细小衬线，字形秀气。", 6313808, "a42b620140f493db42f741351dfbf343c0936d58588ee8004b8b2a218d997ff1"),
            new CatalogFont("mashanzheng", "马善政楷书", "Ma Shan Zheng", "MaShanZheng-Regular.ttf", "保留毛笔提按和收锋的手写楷书。", 5857936, "6d2546bb189c732a8ca29af9e22457b152387d158aa459e4ac2ce1e51788b7fb"),
            new CatalogFont("notosanssc", "Noto Sans 简体中文", "Noto Sans SC", "NotoSansSC[wght].ttf", "笔画简洁的中文黑体，适合阅读界面文字。", 17772300, "a3041811a78c361b1de50f953c805e0244951c21c5bd412f7232ef0d899af0da")
        };
        public string LicenseText()
        {
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(Id + ".OFL")))
                return reader.ReadToEnd();
        }
    }

    internal static class CatalogDownload
    {
        private const string Revision = "4662aa00aa3cbe69de11428b65ead922c2ab9683";
        private const int Block = 384 * 1024;
        private static readonly HttpClient Client = NewClient();
        private static HttpClient NewClient()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            ServicePointManager.DefaultConnectionLimit = Math.Max(6, ServicePointManager.DefaultConnectionLimit);
            return new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        }
        private static async Task<int> ReadBlock(CatalogFont font, byte[] result, int start, CancellationToken cancel)
        {
            var path = "/ofl/" + font.Id + "/" + Uri.EscapeDataString(font.Filename) + "?part=" + start;
            string[] urls = {
                "https://raw.githubusercontent.com/google/fonts/" + Revision + path,
                "https://cdn.jsdelivr.net/gh/google/fonts@" + Revision + path
            };
            int end = Math.Min(start + Block, result.Length) - 1;
            Exception last = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                using (var request = new HttpRequestMessage(HttpMethod.Get, urls[attempt % urls.Length]))
                {
                    request.Headers.Range = new RangeHeaderValue(start, end);
                    deadline.CancelAfter(TimeSpan.FromSeconds(75));
                    try
                    {
                        using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false))
                        using (deadline.Token.Register(response.Dispose))
                        {
                            response.EnsureSuccessStatusCode();
                            int count = end - start + 1;
                            if (response.StatusCode == HttpStatusCode.PartialContent)
                            {
                                var range = response.Content.Headers.ContentRange;
                                if (range == null || range.From != start || range.To != end || range.Length != result.Length)
                                    throw new InvalidDataException("下载源返回的字体分段不完整。");
                            }
                            else if (response.StatusCode == HttpStatusCode.OK && start == 0) count = result.Length;
                            else throw new IOException("下载源不支持此分段，正在重试。");
                            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            {
                                int read = 0;
                                while (read < count)
                                {
                                    var n = await stream.ReadAsync(result, start + read, Math.Min(65536, count - read), deadline.Token).ConfigureAwait(false);
                                    if (n == 0) throw new EndOfStreamException("字体下载中断。");
                                    read += n;
                                }
                                return read;
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        cancel.ThrowIfCancellationRequested();
                        last = error;
                    }
                }
            }
            throw new IOException("无法从字体库完成下载，请检查网络后重试。", last);
        }
        public static async Task Fetch(CatalogFont font, string output, IProgress<int> progress, CancellationToken token)
        {
            var bytes = new byte[font.Size];
            int completed = await ReadBlock(font, bytes, 0, token).ConfigureAwait(false);
            progress.Report(completed * 100 / bytes.Length);
            int cursor = Block;
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                if (completed != bytes.Length)
                {
                    Func<Task> worker = async delegate
                    {
                        try
                        {
                            int offset;
                            while ((offset = Interlocked.Add(ref cursor, Block) - Block) < bytes.Length)
                            {
                                var size = await ReadBlock(font, bytes, offset, stop.Token).ConfigureAwait(false);
                                progress.Report(Interlocked.Add(ref completed, size) * 100 / bytes.Length);
                            }
                        }
                        catch { stop.Cancel(); throw; }
                    };
                    await Task.WhenAll(Enumerable.Range(0, 4).Select(i => worker())).ConfigureAwait(false);
                }
            }
            token.ThrowIfCancellationRequested();
            File.WriteAllBytes(output, bytes);
            if (FontLibrary.Sha256(output) != font.Hash)
            {
                FontLibrary.TryDelete(output);
                throw new InvalidDataException("文件校验失败，请重新下载。");
            }
        }
        public static async Task<string> FetchLink(Uri uri, string temp, IProgress<string> progress, CancellationToken cancel)
        {
            const long limit = 256L * 1024 * 1024;
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false })
            using (var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan })
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                for (int hop = 0; hop < 8; hop++)
                {
                    if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps)
                        throw new InvalidDataException("请输入字体文件的 HTTPS 下载链接。");
                    using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                    {
                        timeout.CancelAfter(TimeSpan.FromSeconds(60));
                        try
                        {
                            using (var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false))
                            using (timeout.Token.Register(response.Dispose))
                            {
                                if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400 && response.Headers.Location != null)
                                {
                                    uri = new Uri(uri, response.Headers.Location);
                                    continue;
                                }
                                response.EnsureSuccessStatusCode();
                                var length = response.Content.Headers.ContentLength;
                                if (length > limit) throw new IOException("直链下载支持最大 256 MB 的字体文件。");
                                string ext = null;
                                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                                {
                                    byte[] buf = new byte[65536];
                                    int header = 0;
                                    while (header < 4)
                                    {
                                        int n = await input.ReadAsync(buf, header, 4 - header, timeout.Token).ConfigureAwait(false);
                                        if (n == 0) throw new EndOfStreamException("下载内容不完整。");
                                        header += n;
                                    }
                                    string tag = System.Text.Encoding.ASCII.GetString(buf, 0, 4);
                                    if (tag == "ttcf") ext = ".ttc";
                                    else if (tag == "OTTO") ext = ".otf";
                                    else if (tag == "true" || (buf[0] == 0 && buf[1] == 1 && buf[2] == 0 && buf[3] == 0)) ext = ".ttf";
                                    else throw new InvalidDataException("链接没有返回 TTF、OTF 或 TTC 字体文件。请使用文件直链。");
                                    output.Write(buf, 0, 4);
                                    var watch = System.Diagnostics.Stopwatch.StartNew();
                                    while (true)
                                    {
                                        timeout.CancelAfter(TimeSpan.FromSeconds(60));
                                        int n = await input.ReadAsync(buf, 0, buf.Length, timeout.Token).ConfigureAwait(false);
                                        if (n == 0) break;
                                        if (output.Length + n > limit) throw new IOException("字体文件超过 256 MB。");
                                        await output.WriteAsync(buf, 0, n, timeout.Token).ConfigureAwait(false);
                                        if (watch.ElapsedMilliseconds > 250)
                                        {
                                            progress.Report(length > 0 ? (output.Length * 100 / length.Value) + "%" : (output.Length / 1048576.0).ToString("0.0") + " MB");
                                            watch.Restart();
                                        }
                                    }
                                    if (length.HasValue && output.Length != length.Value) throw new EndOfStreamException("下载中断，请重试。");
                                }
                                cancel.ThrowIfCancellationRequested();
                                File.Move(temp, temp + ext);
                                return temp + ext;
                            }
                        }
                        catch (Exception)
                        {
                            cancel.ThrowIfCancellationRequested();
                            if (timeout.IsCancellationRequested) throw new IOException("下载连接超时，请重试。");
                            throw;
                        }
                    }
                }
            }
            throw new IOException("此链接重定向次数过多。");
        }
    }
}
