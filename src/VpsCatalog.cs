using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml.Linq;

namespace FontDesk
{
    internal sealed class CatalogSource
    {
        public readonly string Id, Name, Address;
        public bool IsBuiltIn { get { return Id == "builtin"; } }
        public CatalogSource(string id, string name, string address)
        {
            Id = id;
            Name = id == "vps" && (name == "我的 VPS" || name == "我的vps") ? "默认配置" : name;
            Address = address;
        }
    }

    internal sealed class CatalogPreferences
    {
        private readonly string path;
        private List<CatalogSource> sources;
        public IEnumerable<CatalogSource> Sources { get { return sources.AsReadOnly(); } }
        public CatalogSource Selected { get; private set; }
        public bool UseVps { get { return !Selected.IsBuiltIn; } }
        public string Address { get { return Selected.Address; } }

        public CatalogPreferences(string directory)
        {
            path = Path.Combine(directory, "catalog.xml");
            sources = new List<CatalogSource> { new CatalogSource("vps", "默认配置", ""), new CatalogSource("builtin", "内置字体库", "") };
            Selected = sources[0];
            if (!File.Exists(path)) return;
            try
            {
                var xml = XElement.Load(path);
                var legacy = (string)xml.Element("address");
                if (legacy != null) sources[0] = new CatalogSource("vps", "默认配置", legacy);
                foreach (var el in xml.Elements("library"))
                {
                    string id = (string)el.Attribute("id"), name = (string)el.Attribute("name");
                    if (String.IsNullOrWhiteSpace(id) || String.IsNullOrWhiteSpace(name) || id == "builtin") continue;
                    var source = new CatalogSource(id, name, (string)el.Element("address") ?? "");
                    if (id == "vps") sources[0] = source;
                    else if (!sources.Any(x => x.Id == id)) sources.Add(source);
                }
                Selected = sources.FirstOrDefault(x => x.Id == (string)xml.Attribute("source")) ?? sources[0];
            }
            catch (System.Xml.XmlException) { /* A damaged preference can be replaced in the address dialog. */ }
        }
        public void Select(string id)
        {
            if (Selected.Id != id) Write(sources, sources.Single(x => x.Id == id));
        }
        public void SaveSource(string id, string name, string address)
        {
            var manifest = VpsCatalog.ManifestUri(address);
            if (String.IsNullOrWhiteSpace(name)) name = manifest.Host;
            var duplicate = sources.FirstOrDefault(x => x.Id != id && x.Address.Length > 0 && SameManifest(x.Address, manifest));
            if (duplicate != null) throw new InvalidDataException("这个地址已保存在「" + duplicate.Name + "」。");
            var source = new CatalogSource(id ?? Guid.NewGuid().ToString("N"), name.Trim(), address.Trim());
            var next = new List<CatalogSource>(sources);
            if (id == null) next.Add(source);
            else
            {
                int index = next.FindIndex(x => x.Id == id && !x.IsBuiltIn);
                if (index < 0) throw new InvalidOperationException("无法编辑这个源。");
                next[index] = source;
            }
            Write(next, source);
        }
        private static bool SameManifest(string address, Uri manifest)
        {
            try { return VpsCatalog.ManifestUri(address) == manifest; } catch(InvalidDataException) { return false; }
        }
        private void Write(List<CatalogSource> next, CatalogSource selected)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                new XElement("catalog", new XAttribute("version", 2), new XAttribute("source", selected.Id),
                    next.Where(x => !x.IsBuiltIn).Select(x => new XElement("library", new XAttribute("id",x.Id),
                        new XAttribute("name",x.Name), new XElement("address",x.Address)))).Save(temp);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
                sources = next;
                Selected = selected;
            }
            finally { FontLibrary.TryDelete(temp); }
        }
    }

    internal static class VpsCatalog
    {
        internal static Uri ManifestUri(string address)
        {
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host.Length == 0)
                throw new InvalidDataException("请输入字体库的 HTTPS 地址。");
            if (uri.AbsolutePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || uri.Query.Length != 0) return uri;
            return new Uri(uri.GetLeftPart(UriPartial.Path).TrimEnd('/') + "/fonts.json");
        }

        internal static async Task<List<CatalogFont>> Load(string address, CancellationToken token, HttpMessageHandler handler = null)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false }) {
                Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2 * 1024 * 1024 })
            {
                var uri = ManifestUri(address);
                for (int i = 0; i < 8; i++)
                {
                    using (var response = await client.GetAsync(uri, token).ConfigureAwait(false))
                    {
                        if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400 && response.Headers.Location != null)
                        {
                            uri = new Uri(uri, response.Headers.Location);
                            if (uri.Scheme != Uri.UriSchemeHttps) throw new IOException("字体库重定向到了非 HTTPS 地址。");
                            continue;
                        }
                        if (response.StatusCode == HttpStatusCode.NotFound) throw new IOException("找不到清单，请检查字体目录或 fonts.json 的地址。");
                        response.EnsureSuccessStatusCode();
                        var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        return Parse(uri, json);
                    }
                }
            }
            throw new IOException("字体库地址重定向次数过多。");
        }

        private static string Field(IDictionary<string, object> fields, string name)
        {
            object value;
            return fields.TryGetValue(name, out value) && value is string ? ((string)value).Trim() : "";
        }
        internal static List<CatalogFont> Parse(Uri origin, string json)
        {
            object root;
            try { root = new JavaScriptSerializer().DeserializeObject(json.TrimStart('\uFEFF')); }
            catch (ArgumentException ex)
            { throw new InvalidDataException("字体库须提供 JSON 清单，每款字体包含 name 和 url。", ex); }
            catch (InvalidOperationException ex)
            { throw new InvalidDataException("无法读取字体库的 JSON 清单。", ex); }
            var wrapper = root as IDictionary<string, object>;
            if (wrapper != null && !wrapper.TryGetValue("fonts", out root)) root = null;
            var rows = root as IList;
            if (rows == null) throw new InvalidDataException("字体清单缺少 fonts 数组。");
            var result = new List<CatalogFont>();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i] as IDictionary<string, object>;
                if (row == null) throw new InvalidDataException("字体清单第 " + (i + 1) + " 项格式无效。");
                string url = Field(row, "url"), name = Field(row, "name"), hash = Field(row,"sha256");
                Uri file;
                if (name.Length == 0 || url.Length == 0 || !Uri.TryCreate(origin, url, out file) || file.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidDataException("字体清单第 " + (i + 1) + " 项需要字体名和有效的下载地址。");
                if (hash.Length > 0 && !Regex.IsMatch(hash, @"\A[a-fA-F0-9]{64}\z"))
                    throw new InvalidDataException("「" + name + "」的 SHA-256 格式无效。");
                result.Add(new CatalogFont(name, Field(row,"family"), Field(row,"description"), file, hash));
            }
            return result;
        }
    }
}
