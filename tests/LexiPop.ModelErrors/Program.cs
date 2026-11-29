using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using LexiPop.Services;

const string secret = "SENSITIVE_RESPONSE_MARKER";

await CheckAsync("翻译接口", async url =>
{
    var translator = new ChatTranslator("custom", "test-key", "test-model", url);
    await translator.TranslateAsync("selected text");
});

await CheckAsync("模型列表接口", async url =>
{
    await ModelProviders.FetchModelsAsync(url, "test-key");
});

var networkError = new HttpRequestException("https://example.test/?token=" + secret);
EnsureSafe(ModelErrorMessage.From(networkError), "网络错误提示");
EnsureSafe(ModelErrorMessage.From(new InvalidOperationException(secret)), "未知响应提示");
Console.WriteLine("模型错误信息净化检查通过。");

async Task CheckAsync(string name, Func<string, Task> request)
{
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var port = ((IPEndPoint)listener.LocalEndpoint).Port;
    var responseTask = RespondOnceAsync(listener);
    try
    {
        await request($"http://127.0.0.1:{port}/chat/completions");
        throw new Exception($"{name}未抛出预期 HTTP 错误。");
    }
    catch (HttpRequestException error) when (error.StatusCode == HttpStatusCode.BadRequest)
    {
        EnsureSafe(error.Message, $"{name}异常消息");
        var userMessage = ModelErrorMessage.From(error);
        EnsureSafe(userMessage, $"{name}界面提示");
        if (!userMessage.Contains("400", StringComparison.Ordinal))
            throw new Exception($"{name}界面提示未保留 HTTP 状态码。");
    }
    await responseTask;
}

async Task RespondOnceAsync(TcpListener listener)
{
    using var client = await listener.AcceptTcpClientAsync();
    using var stream = client.GetStream();
    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
    var body = $"{{\"error\":\"{secret}\"}}";
    var response = $"HTTP/1.1 400 Bad Request\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}";
    await stream.WriteAsync(Encoding.UTF8.GetBytes(response));
}

void EnsureSafe(string message, string context)
{
    if (message.Contains(secret, StringComparison.Ordinal))
        throw new Exception($"{context}泄露了模拟接口的错误正文。");
}
