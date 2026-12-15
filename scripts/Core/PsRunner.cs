using System.Diagnostics;
using System.Text;

namespace Rtut.Core;

/// <summary>
/// 进程级命令执行器。
/// 和旧的 PsTool.Run 的区别：全程异步、支持取消、超时后连**进程树**一起杀，
/// 输出用事件回调收集而不是 ReadToEndAsync().Result —— 后者在子进程继承了
/// stdout 管道时会永远等不到 EOF，把调用方（以前是 Godot 主线程）锁死。
/// </summary>
public static class PsRunner
{
    /// <summary>单条命令的默认超时（毫秒）。</summary>
    public const int DefaultTimeoutMs = 60_000;

    /// <summary>输出上限，超出截断。</summary>
    const int MaxOutput = 8000;

    /// <summary>杀掉进程树后，最多再给读线程多少毫秒收尾。</summary>
    const int DrainGraceMs = 1500;

    /// <summary>在 PowerShell 里执行一段命令，返回 stdout+stderr 合并文本。可被 CancellationToken 打断。</summary>
    public static async Task<string> RunAsync(string cmd, int timeoutMs = DefaultTimeoutMs,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return "empty command";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            // 通过 stdin 喂脚本，避免 -Command 拼接转义地狱
            Arguments = "-NoProfile -ExecutionPolicy Bypass -Command -",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        var outBuf = new StringBuilder();
        var errBuf = new StringBuilder();
        var gate = new object();   // 读线程和主流程都会动 buffer，加把锁最省心

        var p = new Process { StartInfo = psi };
        // 事件回调是异步线程投递的，两个流各自 Append
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (gate) { if (outBuf.Length < MaxOutput) outBuf.AppendLine(e.Data); }
        };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (gate) { if (errBuf.Length < MaxOutput) errBuf.AppendLine(e.Data); }
        };

        try
        {
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            // 用 stdin 投喂，先把编码摆正再发命令
            await p.StandardInput.WriteLineAsync("[Console]::OutputEncoding=[System.Text.Encoding]::UTF8");
            await p.StandardInput.WriteLineAsync(cmd);
            p.StandardInput.Close();

            bool finished;
            try
            {
                // WaitForExitAsync 支持取消；用 linked cts 把超时也变成一个取消
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
                linked.CancelAfter(timeoutMs);
                await p.WaitForExitAsync(linked.Token);
                finished = true;
            }
            catch (OperationCanceledException)
            {
                finished = false;   // 超时或外部取消，下面统一收尾
            }

            if (!finished)
            {
                // 关键：整棵进程树一起杀。只杀 powershell.exe 会留下继承了管道的孙进程，
                // 管道永不关闭 → 读线程永不返回 → 主线程被拖死。
                KillTree(p);
                // 给读线程一点时间把已缓冲的输出吐完，然后主动断掉读取
                await Task.Delay(DrainGraceMs).ConfigureAwait(false);
                try { p.CancelOutputRead(); } catch { }
                try { p.CancelErrorRead(); } catch { }
                var partial = Join(outBuf, errBuf, gate);
                var why = ct.IsCancellationRequested ? "cancelled" : "timeout 60s";
                return string.IsNullOrWhiteSpace(partial) ? why : why + "\n" + partial;
            }

            // 正常结束也等一下读取线程把最后几行刷完
            try { p.WaitForExit(DrainGraceMs); } catch { }

            var output = Join(outBuf, errBuf, gate);
            return string.IsNullOrWhiteSpace(output) ? "(no output)" : output.Trim();
        }
        catch (Exception ex)
        {
            return "error: " + ex.Message;
        }
        finally
        {
            try { if (p.HasExited == false) KillTree(p); } catch { }
            try { p.Dispose(); } catch { }
        }
    }

    /// <summary>合并 stdout/stderr，按上限截断。</summary>
    static string Join(StringBuilder outBuf, StringBuilder errBuf, object gate)
    {
        lock (gate)
        {
            var output = outBuf.ToString();
            if (errBuf.Length > 0) output += "\n" + errBuf;
            if (output.Length > MaxOutput) output = output[..MaxOutput] + "\n...(truncated)";
            return output;
        }
    }

    static void KillTree(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
    }

    /// <summary>同步包装，给旧调用点/插件留的兼容口。</summary>
    public static string Run(string cmd) => RunAsync(cmd).GetAwaiter().GetResult();
}
