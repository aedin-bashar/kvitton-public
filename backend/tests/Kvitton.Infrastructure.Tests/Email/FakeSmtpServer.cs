using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Kvitton.Infrastructure.Tests.Email;

internal sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Task _loop;
    private bool _disposed;

    private FakeSmtpServer(TcpListener listener, bool advertiseAuth)
    {
        _listener = listener;
        AdvertisesAuth = advertiseAuth;
        _loop = Task.Run(() => AcceptAsync(_cancellation.Token));
    }

    public bool AdvertisesAuth { get; }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public List<string> Commands { get; } = [];

    public string? Data { get; private set; }

    public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static FakeSmtpServer Start(bool advertiseAuth = false)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);

        listener.Start();

        return new FakeSmtpServer(listener, advertiseAuth);
    }

    public (string UserName, string Password)? DecodeAuth()
    {
        var line = Commands.Find(command =>
            command.StartsWith("AUTH PLAIN ", StringComparison.OrdinalIgnoreCase));

        if (line is null)
        {
            return null;
        }

        var parts = Encoding.UTF8
            .GetString(Convert.FromBase64String(line["AUTH PLAIN ".Length..]))
            .Split('\0');

        return parts.Length >= 3 ? (parts[1], parts[2]) : null;
    }

    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);

            await using var stream = client.GetStream();

            using var reader = new StreamReader(stream, Encoding.UTF8);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false))
            {
                AutoFlush = true,
                NewLine = "\r\n",
            };

            await writer.WriteLineAsync("220 fake.kvitton.test ESMTP").ConfigureAwait(false);

            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                Commands.Add(line);

                if (line.StartsWith("EHLO", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("HELO", StringComparison.OrdinalIgnoreCase))
                {
                    if (AdvertisesAuth)
                    {
                        await writer.WriteLineAsync("250-fake.kvitton.test").ConfigureAwait(false);
                        await writer.WriteLineAsync("250 AUTH PLAIN").ConfigureAwait(false);
                    }
                    else
                    {
                        await writer.WriteLineAsync("250 fake.kvitton.test").ConfigureAwait(false);
                    }
                }
                else if (line.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("235 2.7.0 Authenticated").ConfigureAwait(false);
                }
                else if (line.StartsWith("DATA", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("354 End data with <CRLF>.<CRLF>").ConfigureAwait(false);

                    var body = new StringBuilder();

                    while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } dataLine
                           && dataLine != ".")
                    {
                        body.AppendLine(dataLine);
                    }

                    Data = body.ToString();

                    await writer.WriteLineAsync("250 2.0.0 Ok: queued").ConfigureAwait(false);
                }
                else if (line.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase))
                {
                    await writer.WriteLineAsync("221 2.0.0 Bye").ConfigureAwait(false);

                    break;
                }
                else
                {
                    await writer.WriteLineAsync("250 2.1.0 Ok").ConfigureAwait(false);
                }
            }
        }
        catch (Exception exception) when (exception
            is OperationCanceledException
            or IOException
            or SocketException
            or ObjectDisposedException
            or InvalidOperationException)
        {
        }
        finally
        {
            Finished.TrySetResult();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        await _cancellation.CancelAsync().ConfigureAwait(false);

        _listener.Stop();

        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _cancellation.Dispose();
    }
}
