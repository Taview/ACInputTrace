using System.Text;

namespace ACInputTrace.Core.Import;

/// <summary>Reads one recorder file asynchronously without tying up a worker while disk I/O is pending.</summary>
internal static class RecordingFile
{
    // StreamReader's default buffer causes many small reads of multi-megabyte lap files.
    private const int ReadBufferBytes = 32 * 1024;

    public static async Task<string> ReadTextAsync(string path, CancellationToken cancellationToken,
        Encoding? encoding = null, FileShare share = FileShare.ReadWrite)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = share,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = ReadBufferBytes
        });
        using var reader = new StreamReader(stream, encoding ?? Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true, bufferSize: ReadBufferBytes);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }
}
