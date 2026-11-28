using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NEXORA.Models;

namespace NEXORA.Services
{
    public sealed class SubscriptionClient
    {
        public async Task<string> DownloadAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) throw new ArgumentException("Subscription URL is empty.");

            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri))
                throw new InvalidOperationException("The subscription URL is invalid.");
            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("Only HTTP and HTTPS subscription URLs are supported.");

            return await Task.Run(() =>
            {
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.Method = "GET";
                request.UserAgent = "NEXORA/0.2";
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var memory = new MemoryStream())
                {
                    var buffer = new byte[8192];
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (memory.Length + read > 5 * 1024 * 1024)
                            throw new InvalidOperationException("Subscription response exceeds 5 MB.");
                        memory.Write(buffer, 0, read);
                    }
                    return Encoding.UTF8.GetString(memory.ToArray());
                }
            });
        }

        public string ReadConfigFile(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException("Configuration file not found.", path);
            if (info.Length > 5 * 1024 * 1024) throw new InvalidOperationException("Configuration file exceeds 5 MB.");
            return File.ReadAllText(path, Encoding.UTF8);
        }

        public ServerNode ImportConfigFile(string path, string sourceId)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            var text = ReadConfigFile(path);
            var protocol = "Configuration";
            var host = "Imported configuration";
            var port = 0;

            if (ext == ".ovpn")
            {
                var hasRemote = Regex.IsMatch(text, @"(?im)^\s*remote\s+[^\s#]+");
                var hasClientOrDevice = Regex.IsMatch(text, @"(?im)^\s*(?:client\b|dev\s+\S+)");
                if (!hasRemote || !hasClientOrDevice)
                    throw new InvalidDataException("This does not look like a valid OpenVPN profile: a remote server and client/dev directive are required.");

                protocol = "OpenVPN";
                var remote = Regex.Match(text, @"(?im)^\s*remote\s+([^\s#]+)(?:\s+(\d+))?");
                if (remote.Success)
                {
                    host = remote.Groups[1].Value;
                    int.TryParse(remote.Groups[2].Value, out port);
                }
            }
            else if (ext == ".conf")
            {
                var hasInterface = Regex.IsMatch(text, @"(?im)^\s*\[Interface\]\s*$");
                var hasPeer = Regex.IsMatch(text, @"(?im)^\s*\[Peer\]\s*$");
                var hasPrivateKey = Regex.IsMatch(text, @"(?im)^\s*PrivateKey\s*=\s*\S+");
                var hasPublicKey = Regex.IsMatch(text, @"(?im)^\s*PublicKey\s*=\s*\S+");
                if (!hasInterface || !hasPeer || !hasPrivateKey || !hasPublicKey)
                    throw new InvalidDataException("This does not look like a WireGuard/AmneziaWG profile: [Interface], [Peer], PrivateKey and PublicKey are required.");

                var isAmnezia = Regex.IsMatch(text, @"(?im)^\s*(Jc|Jmin|Jmax|S1|S2|H1|H2|H3|H4)\s*=");
                protocol = isAmnezia ? "AmneziaWG" : "WireGuard";
                var endpoint = Regex.Match(text, @"(?im)^\s*Endpoint\s*=\s*(\[[^\]]+\]|[^:\s]+)(?::(\d+))?");
                if (endpoint.Success)
                {
                    host = endpoint.Groups[1].Value.Trim('[', ']');
                    int.TryParse(endpoint.Groups[2].Value, out port);
                }
            }
            else
            {
                throw new InvalidOperationException("Only .ovpn and WireGuard/AmneziaWG .conf files are supported here.");
            }

            var configFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NEXORA", "Configs");
            Directory.CreateDirectory(configFolder);
            var storedPath = Path.Combine(configFolder, Guid.NewGuid().ToString("N") + ext);
            File.Copy(path, storedPath, false);

            return new ServerNode
            {
                Name = Path.GetFileNameWithoutExtension(path),
                Protocol = protocol,
                Host = host,
                Port = port,
                SourceId = sourceId,
                ConfigFile = storedPath
            };
        }
    }
}