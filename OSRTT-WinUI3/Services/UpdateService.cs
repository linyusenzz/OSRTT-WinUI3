using System;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace OSRTT_WinUI3.Services
{
    /// <summary>
    /// Service for checking GitHub releases for software and firmware updates.
    /// </summary>
    public class UpdateService
    {
        private const string LatestReleaseUrl = "https://api.github.com/repos/andymanic/OSRTT/releases/latest";
        private readonly HttpClient _http;

        public string? LatestVersion { get; private set; }
        public string? DownloadUrl { get; private set; }
        public string? ChangelogUrl { get; private set; }
        public bool UpdateAvailable { get; private set; }

        public UpdateService()
        {
            _http = new HttpClient();
            _http.DefaultRequestHeaders.Add("User-Agent", "OSRTT-WinUI3");
        }

        public async Task<bool> CheckForUpdateAsync(string currentVersion)
        {
            try
            {
                string response = await _http.GetStringAsync(LatestReleaseUrl);
                var json = JObject.Parse(response);

                string? tagName = json["tag_name"]?.ToString();
                LatestVersion = tagName?.TrimStart('v', 'V');
                ChangelogUrl = json["html_url"]?.ToString();

                var assets = json["assets"];
                if (assets != null)
                {
                    foreach (var asset in assets)
                    {
                        string? url = asset["browser_download_url"]?.ToString();
                        if (url != null && url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            DownloadUrl = url;
                            break;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(LatestVersion) && !string.IsNullOrEmpty(currentVersion))
                {
                    if (Version.TryParse(LatestVersion, out var latest) &&
                        Version.TryParse(currentVersion, out var current))
                    {
                        UpdateAvailable = latest > current;
                    }
                }

                return UpdateAvailable;
            }
            catch (Exception)
            {
                UpdateAvailable = false;
                return false;
            }
        }

        public async Task<string?> GetLatestFirmwareUrlAsync()
        {
            try
            {
                string response = await _http.GetStringAsync(LatestReleaseUrl);
                var json = JObject.Parse(response);
                var assets = json["assets"];
                if (assets != null)
                {
                    foreach (var asset in assets)
                    {
                        string? url = asset["browser_download_url"]?.ToString();
                        if (url != null && url.Contains(".ino.bin"))
                        {
                            return url;
                        }
                    }
                }
            }
            catch { }
            return null;
        }
    }
}