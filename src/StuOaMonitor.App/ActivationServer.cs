using System.IO;
using System.IO.Pipes;
using System.Windows;

namespace StuOaMonitor;

public static class ActivationServer
{
    // 与 Mutex 使用同一个 GUID，保证唯一性
    // 例如: $"StuOaMonitor_Activate_{GuidAttr.Value}"

    public static async Task RunAsync(Action onActivate)
    {
        while (true)
        {
            using var pipe = new NamedPipeServerStream(
                AppIdentity.PipeName,
                PipeDirection.In,
                1, // 只允许一个客户端连接
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            await pipe.WaitForConnectionAsync();

            using var reader = new StreamReader(pipe);
            var message = await reader.ReadLineAsync();

            if (message == "ACTIVATE")
            {
                // 在 UI 线程上执行窗口恢复
                // 使用异步，避免旧实例的 UI 线程很忙，导致管道循环会被卡住，后续的激活请求要排队等待
                await Application.Current.Dispatcher.InvokeAsync(onActivate);
            }
        }
    }
}
