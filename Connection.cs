using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;

namespace WarehouseLinkCheck
{
    internal sealed class BaseEntry
    {
        public string Title, Kind;
        public Uri Service;
        public override string ToString() { return Title; }

        public static string DefaultList {
            get {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                    "1C", "1CEStart", "ibases.v8i");
            }
        }

        public static List<BaseEntry> Read(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (file.Length > 4 * 1024 * 1024) throw new InvalidDataException();
                var bytes = new byte[(int)file.Length];
                int n = 0;
                while (n < bytes.Length)
                {
                    int m = file.Read(bytes, n, bytes.Length - n);
                    if (m == 0) throw new EndOfStreamException();
                    n += m;
                }
                string text;
                try {
                    using (var r = new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false, true), true))
                        text = r.ReadToEnd();
                } catch (DecoderFallbackException) { text = Encoding.GetEncoding(1251).GetString(bytes); }
                return Parse(text);
            }
        }

        public static List<BaseEntry> Parse(string text)
        {
            var result = new List<BaseEntry>();
            string title = null;
            foreach (string input in text.Split('\n'))
            {
                string line = input.Trim().TrimStart('\uFEFF');
                if (line.Length > 1 && line[0] == '[' && line.EndsWith("]"))
                {
                    title = line.Substring(1, line.Length-2).Trim();
                    continue;
                }
                if (String.IsNullOrEmpty(title) || line.Length > 16000) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0 || !line.Substring(0, eq).Trim().Equals("Connect", StringComparison.OrdinalIgnoreCase)) continue;
                var entry = new BaseEntry {Title = title, Kind = "Неизвестный формат подключения"};
                var connect = line.Substring(eq+1).Trim();
                var m = Regex.Match(connect, @"^\s*(WS|File|Srvr|Ref)\s*=\s*(?:""([^""]*)""|([^;""\s]+))\s*(?:;|$)",
                                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (m.Success)
                {
                    switch (m.Groups[1].Value.ToUpperInvariant())
                    {
                        case "SRVR": case "REF": entry.Kind = "Сервер 1С (Srvr / Ref)"; break;
                        case "FILE": entry.Kind = "Файловая база 1С"; break;
                        case "WS":
                            entry.Kind = "Веб-публикация 1С (WS)";
                            string address = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                            entry.Service = StandardService(address);
                            if (entry.Service != null) entry.Kind += " · " + entry.Service.Scheme.ToUpperInvariant();
                            break;
                    }
                }
                result.Add(entry);
                title = null;
            }
            return result;
        }

        static Uri StandardService(string address)
        {
            Uri site;
            if (address.Length > 2048 || address.IndexOfAny(new char[]{'\\','?','#','@',';','\t','\r','\n'}) >= 0 ||
                !Uri.TryCreate(address, UriKind.Absolute, out site) ||
                (site.Scheme != Uri.UriSchemeHttps && site.Scheme != Uri.UriSchemeHttp) ||
                site.UserInfo.Length != 0 || site.IsLoopback || site.Host.Length == 0 ||
                site.HostNameType == UriHostNameType.Unknown || site.Port <= 0) return null;
            string clean = Uri.UnescapeDataString(address);
            if (clean.IndexOfAny(new char[]{'\\','?','#','@',';','\t','\r','\n','\0'}) >= 0 ||
                Regex.IsMatch(clean, @"/\.{1,2}(/|$)") || Regex.IsMatch(address, @"(?i)%(?:25|2f|5c)")) return null;
            string root = site.GetLeftPart(UriPartial.Path).TrimEnd('/');
            Uri service;
            if (!Uri.TryCreate(root + "/odata/standard.odata/", UriKind.Absolute, out service) ||
                site.Authority != service.Authority || site.Scheme != service.Scheme) return null;
            return service;
        }
    }

    internal static class Check
    {
        public const int Limit = 4 * 1024 * 1024;
        public const string NoTest = "проверка не запускалась.";
        public const string UnknownBody = "HTTP 200. Ответ получен, но каталог OData не распознан. Возможно, это страница входа.";

        public static string Status(int code)
        {
            string p = "HTTP " + code + ". ";
            if (code == 401) return p + "Сервер требует входа. Наличие OData и права пользователя не установлены.";
            if (code == 403) return p + "Этот запрос отклонён. Права пользователя 1С не проверялись.";
            if (code == 404) return p + "По стандартному пути сервис не найден. Возможна другая настройка публикации.";
            if (code == 407) return p + "Прокси требует входа. Проверка не завершена.";
            if (code >= 300 && code <= 399) return p + "Сервер перенаправил запрос. Переход не выполнялся.";
            return p + "Доступность каталога OData не подтверждена.";
        }

        public static string Document(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > Limit) return UnknownBody;
            var settings = new XmlReaderSettings {
                XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = Limit, IgnoreComments = true, IgnoreProcessingInstructions = true
            };
            const string app = "http://www.w3.org/2007/app";
            bool stock = false, workspace = false;
            try
            {
                using (var xml = XmlReader.Create(new MemoryStream(bytes), settings))
                {
                    xml.MoveToContent();
                    if (xml.LocalName != "service" || xml.NamespaceURI != app) return UnknownBody;
                    while (xml.Read())
                    {
                        if (xml.NodeType != XmlNodeType.Element || xml.NamespaceURI != app) continue;
                        if (xml.LocalName == "workspace" && xml.Depth == 1) workspace = true;
                        if (xml.LocalName != "collection" || xml.Depth != 2) continue;
                        string path = Uri.UnescapeDataString(xml.GetAttribute("href") ?? "").TrimEnd('/');
                        var name = path.Substring(path.LastIndexOf('/') + 1);
                        if (name.Equals("AccumulationRegister_ТоварыНаСкладах", StringComparison.OrdinalIgnoreCase))
                            stock = true;
                    }
                }
            }
            catch (XmlException) { return UnknownBody; }
            catch (UriFormatException) { return UnknownBody; }
            if (!workspace) return UnknownBody;
            return "HTTP 200. Каталог OData доступен. " + (stock
                ? "В нём указан регистр «Товары на складах»."
                : "Типовое имя регистра «Товары на складах» не найдено. Название или состав могут отличаться.");
        }

        public static async Task<string> Service(BaseEntry entry, HttpMessageHandler transport)
        {
            if (entry == null || entry.Service == null) throw new InvalidOperationException();
            using (var client = new HttpClient(transport))
            {
                client.Timeout = TimeSpan.FromSeconds(12);
                client.MaxResponseContentBufferSize = Limit;
                client.DefaultRequestHeaders.Accept.ParseAdd("application/atomsvc+xml, application/xml;q=0.9, text/xml;q=0.8, */*;q=0.1");
                try
                {
                    using (var response = await client.GetAsync(entry.Service).ConfigureAwait(false))
                    {
                        int code = (int)response.StatusCode;
                        if (code != 200) return Status(code);
                        if (response.Content == null) return UnknownBody;
                        return Document(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
                    }
                }
                catch (OperationCanceledException) { return "Ответ не получен за 12 секунд."; }
                catch (HttpRequestException) { return "Не удалось получить ответ. Возможны ограничения сети, TLS или размера ответа."; }
                catch (IOException) { return "Соединение прервалось до завершения проверки."; }
            }
        }

        public static HttpClientHandler Options()
        {
            return new HttpClientHandler {
                AllowAutoRedirect = false, UseDefaultCredentials = false, Credentials = null, PreAuthenticate = false,
                UseCookies = false, ClientCertificateOptions = ClientCertificateOption.Manual,
                AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip
            };
        }

        public static readonly string[] Delivery = {
            "Пока не проверял", "Есть расписание и сетевой каталог", "Есть расписание и рабочая почта",
            "Есть оба способа доставки по расписанию", "Есть команда, варианты доставки не проверял",
            "Не нашёл команду рассылки", "В 1С указано, что нет прав на рассылку"
        };

        public static string Summary(BaseEntry entry, string outcome, int delivery)
        {
            return "Связь с 1С  •  Склад и контейнеры" +
                "\r\nПодключение — " + (entry == null ? "база не выбрана" : entry.Kind) +
                "\r\nOData — " + outcome +
                "\r\nРассылка в 1С (выбрано вручную) — " + Delivery[Math.Max(0,delivery)] +
                "\r\nОстатки и движения не запрашивались. Вход в 1С не выполнялся.";
        }
    }
}
