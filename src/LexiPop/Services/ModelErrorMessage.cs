using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace LexiPop.Services;

/// <summary>将模型请求异常转换为不包含接口响应正文、地址或凭据的界面提示。</summary>
public static class ModelErrorMessage
{
    public static string From(Exception exception) => exception switch
    {
        OperationCanceledException => "请求超时或已取消，请稍后重试。",
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden } =>
            "身份验证失败，请检查 API Key 和模型权限。",
        HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests } =>
            "请求过于频繁或额度不足，请稍后重试。",
        HttpRequestException { StatusCode: { } status } =>
            $"模型服务返回 HTTP {(int)status}，请检查配置或稍后重试。",
        HttpRequestException => "无法连接模型服务，请检查网络和接口地址。",
        JsonException or KeyNotFoundException or InvalidOperationException =>
            "模型服务返回的内容无法使用，请检查模型是否支持文本聊天。",
        ArgumentException => "接口地址无效，请填写完整的 HTTP 或 HTTPS 地址。",
        _ => "请求失败，请检查模型配置或稍后重试。",
    };
}
