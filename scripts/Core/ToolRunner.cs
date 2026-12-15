using System.Text.Json.Nodes;
using Rtut.PluginApi;

namespace Rtut.Core;

/// <summary>
/// 统一的工具调用入口：把同步的 ITool.Invoke 丢到线程池，主线程只 await 结果。
/// 额外提供两道保险 —— 单次调用超时、外部取消（切会话/关窗/用户点结束）。
/// 任何工具（含插件）都不会再把 UI 线程卡住。
/// </summary>
public static class ToolRunner
{
    /// <summary>给插件工具兜底的超时（毫秒）。PsTool 自己在内部另有 60s 超时。</summary>
    public const int DefaultTimeoutMs = 120_000;

    /// <summary>异步执行一个工具。永不抛异常（除取消外），统一返回字符串结果。</summary>
    public static async Task<string> RunAsync(ITool tool, string argumentsJson,
        int timeoutMs = DefaultTimeoutMs, CancellationToken ct = default)
    {
        if (tool == null) return "unknown tool";
        if (ct.IsCancellationRequested) return "cancelled";
        try
        {
            // 工具是同步签名（ITool 在 PluginApi 里，不能改），只能靠 Task.Run 挪出主线程
            var task = Task.Run(() => tool.Invoke(argumentsJson), ct);
            // WaitAsync：超时或取消时立刻放手，不等那个线程自己结束
            return await task.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs), ct);
        }
        catch (TimeoutException)
        {
            return $"tool timeout ({timeoutMs / 1000}s): {tool.Name}";
        }
        catch (OperationCanceledException)
        {
            return "cancelled";
        }
        catch (Exception ex)
        {
            return "tool error: " + ex.Message;
        }
    }

    /// <summary>工具调用参数里的命令原文，给授权卡片展示用。</summary>
    public static string CommandOf(string argumentsJson)
    {
        try
        {
            var n = JsonNode.Parse(argumentsJson);
            var c = n?["command"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(c) ? argumentsJson : c;
        }
        catch { return argumentsJson; }
    }
}
