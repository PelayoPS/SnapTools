using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Windows.Web.Http;
using Windows.Web.Http.Filters;
using HttpClient = Windows.Web.Http.HttpClient; // la de Windows: no engorda el ejecutable
using HttpCompletionOption = Windows.Web.Http.HttpCompletionOption;

namespace SnapTools.App.Updates;

/// <summary>Las únicas conexiones de SnapTools: sin cookies, sin caché y sin más identificación que el nombre de la app.</summary>
internal static class UpdateHttp
{
    private const long MaxTextBytes = 4 << 20; // la lista de versiones ocupa muchísimo menos
    private static readonly TimeSpan s_textTimeout = TimeSpan.FromSeconds(20), s_fileTimeout = TimeSpan.FromMinutes(15);

    public static async Task<string> GetTextAsync(Uri uri, string? accept = null)
    {
        using var client = CreateClient();
        if (accept is not null) client.DefaultRequestHeaders.Accept.ParseAdd(accept);
        using var timeout = new CancellationTokenSource(s_textTimeout);
        using var text = new MemoryStream();
        await GetAsync(client, uri, text, MaxTextBytes, timeout.Token);
        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    public static async Task DownloadAsync(Uri uri, string path, long maxBytes)
    {
        using var client = CreateClient();
        using var timeout = new CancellationTokenSource(s_fileTimeout);
        await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        await GetAsync(client, uri, target, maxBytes, timeout.Token);
    }

    private static async Task GetAsync(HttpClient client, Uri uri, Stream target, long maxBytes, CancellationToken cancel)
    {
        using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).AsTask(cancel);
        response.EnsureSuccessStatusCode();
        using var source = (await response.Content.ReadAsInputStreamAsync().AsTask(cancel)).AsStreamForRead();
        var buffer = new byte[128 * 1024];
        long total = 0;
        while (await source.ReadAsync(buffer, cancel) is var read and > 0)
        {
            total += read;
            if (total > maxBytes) throw new InvalidDataException("La descarga es demasiado grande.");
            await target.WriteAsync(buffer.AsMemory(0, read), cancel);
        }
    }

    private static HttpClient CreateClient()
    {
        var filter = new HttpBaseProtocolFilter { AllowUI = false, CookieUsageBehavior = HttpCookieUsageBehavior.NoCookies };
        filter.CacheControl.ReadBehavior = HttpCacheReadBehavior.NoCache;
        filter.CacheControl.WriteBehavior = HttpCacheWriteBehavior.NoCache;
        var client = new HttpClient(filter);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SnapTools"); // GitHub lo exige
        return client;
    }
}
