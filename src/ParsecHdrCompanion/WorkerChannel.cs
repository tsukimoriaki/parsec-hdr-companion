using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ParsecHdrCompanion;

internal static class WorkerChannel
{
    private const int MaxMessageBytes = 128 * 1024;
    private static readonly string PipeName = GetPipeName();
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    private static string GetPipeName()
    {
        using var process = Process.GetCurrentProcess();
        return $"ParsecSdrAvalonia-{process.SessionId}";
    }

    internal static async Task<WorkerState> Send(WorkerRequest request, int timeout = 1800)
    {
        using var deadline = new CancellationTokenSource(timeout);
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, Options);
        await pipe.ConnectAsync(deadline.Token).ConfigureAwait(false);
        await Write(pipe, request, CompanionJson.Default.WorkerRequest, deadline.Token).ConfigureAwait(false);
        return await Read(pipe, CompanionJson.Default.WorkerState, deadline.Token).ConfigureAwait(false);
    }

    internal static async Task Listen(Func<WorkerRequest, Task<WorkerState>> dispatch, CancellationToken shutdown)
    {
        while (!shutdown.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options);
            try
            {
                await pipe.WaitForConnectionAsync(shutdown).ConfigureAwait(false);
                using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
                requestTimeout.CancelAfter(2500);
                var request = await Read(pipe, CompanionJson.Default.WorkerRequest, requestTimeout.Token).ConfigureAwait(false);
                var response = await dispatch(request).WaitAsync(requestTimeout.Token).ConfigureAwait(false);
                await Write(pipe, response, CompanionJson.Default.WorkerState, requestTimeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or OperationCanceledException)
            {
                // A settings window may close while a request is in flight.
            }
        }
    }

    private static async Task<T> Read<T>(Stream stream, JsonTypeInfo<T> type, CancellationToken cancel)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, cancel).ConfigureAwait(false);
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is <= 0 or > MaxMessageBytes)
            throw new InvalidDataException(AppText.Get(TextId.InvalidMessage));
        byte[] bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, cancel).ConfigureAwait(false);
        return JsonSerializer.Deserialize(bytes, type) ?? throw new InvalidDataException(AppText.Get(TextId.InvalidMessage));
    }

    private static async Task Write<T>(Stream stream, T message, JsonTypeInfo<T> type, CancellationToken cancel)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message, type);
        if (bytes.Length > MaxMessageBytes)
            throw new InvalidDataException(AppText.Get(TextId.MessageTooLong));
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await stream.WriteAsync(header, cancel).ConfigureAwait(false);
        await stream.WriteAsync(bytes, cancel).ConfigureAwait(false);
        await stream.FlushAsync(cancel).ConfigureAwait(false);
    }
}
