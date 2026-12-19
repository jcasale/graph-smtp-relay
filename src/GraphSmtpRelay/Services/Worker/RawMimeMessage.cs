namespace GraphSmtpRelay.Services.Worker;

using System.Buffers;
using System.Buffers.Text;

using MimeKit;

/// <summary>
/// Represents a message whose top-level headers can be rewritten without interpreting its body.
/// </summary>
internal sealed class RawMimeMessage
{
    private readonly ReadOnlySequence<byte> _body;
    private readonly bool _restoreBodyTerminator;

    /// <summary>
    /// Initializes a new instance of the <see cref="RawMimeMessage"/> class.
    /// </summary>
    /// <param name="headers">The parsed top-level headers.</param>
    /// <param name="body">The original SMTP body slice.</param>
    /// <param name="restoreBodyTerminator">Whether to restore the CRLF consumed by DATA framing in the body.</param>
    private RawMimeMessage(HeaderList headers, ReadOnlySequence<byte> body, bool restoreBodyTerminator)
    {
        Headers = headers;
        _body = body;
        _restoreBodyTerminator = restoreBodyTerminator;
    }

    /// <summary>
    /// Gets the top-level headers, including the original MIME content headers.
    /// </summary>
    public HeaderList Headers { get; }

    /// <summary>
    /// Parses only the headers from a SmtpServer DATA callback buffer.
    /// </summary>
    /// <param name="buffer">The dot-unstuffed buffer, excluding the final CRLF consumed by SmtpServer.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The parsed headers and a borrowed slice of the untouched body.</returns>
    /// <exception cref="FormatException">The header section is missing or malformed.</exception>
    public static async Task<RawMimeMessage> LoadAsync(ReadOnlySequence<byte> buffer, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var (headerBytes, body, restoreBodyTerminator) = Split(buffer);
        await using var stream = new MemoryStream(headerBytes, writable: false);
        var headers = await HeaderList.LoadAsync(stream, cancellationToken);

        if (headers.Count == 0)
        {
            throw new FormatException("The message has no headers.");
        }

        return new(headers, body, restoreBodyTerminator);
    }

    /// <summary>
    /// Serializes the headers and directly base64-encodes them and the original body into one seekable request stream.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A read-only stream containing the unwrapped ASCII base64 representation.</returns>
    public async Task<MemoryStream> EncodeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Serialize MIME headers with RFC-compliant CRLF line endings, regardless of the host operating system.
        var options = FormatOptions.Default.Clone();
        options.NewLineFormat = NewLineFormat.Dos;

        using var headerStream = new MemoryStream();
        await Headers.WriteToAsync(options, headerStream, cancellationToken);

        var headerLength = checked((int)headerStream.Length);
        var bodyLength = checked((int)_body.Length);
        var length = checked(headerLength + bodyLength + (_restoreBodyTerminator ? 2 : 0));

        var buffer = GC.AllocateUninitializedArray<byte>(Base64.GetMaxEncodedToUtf8Length(length));

        // Assemble the original MIME message in the encoding buffer.
        headerStream.GetBuffer().AsSpan(0, headerLength).CopyTo(buffer);
        _body.CopyTo(buffer.AsSpan(headerLength, bodyLength));

        // Restore the final body line ending consumed by SMTP DATA framing.
        if (_restoreBodyTerminator)
        {
            "\r\n"u8.CopyTo(buffer.AsSpan(length - 2));
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Expand the MIME message into its Base64 representation in place.
        var status = Base64.EncodeToUtf8InPlace(buffer, length, out var written);

        if (status != OperationStatus.Done || written != buffer.Length)
        {
            throw new InvalidOperationException("Unable to encode the MIME message as base64.");
        }

        return new(buffer, writable: false);
    }

    /// <summary>
    /// Separates the headers from the body and normalizes header-only messages to an empty body.
    /// </summary>
    /// <param name="buffer">The received SMTP DATA buffer.</param>
    /// <returns>The complete header section, original body slice and body CRLF restoration flag.</returns>
    private static (byte[] Headers, ReadOnlySequence<byte> Body, bool RestoreBodyTerminator) Split(ReadOnlySequence<byte> buffer)
    {
        var reader = new SequenceReader<byte>(buffer);
        if (reader.TryReadTo(out ReadOnlySequence<byte> _, "\r\n\r\n"u8, advancePastDelimiter: true))
        {
            var headerBytes = buffer.Slice(0, reader.Consumed).ToArray();
            ValidateHeaders(headerBytes);

            return (headerBytes, buffer.Slice(reader.Position), true);
        }

        // A field needs at least a name and a colon before the final CRLF.
        if (buffer.Length < 2)
        {
            throw new FormatException("The message has no valid header fields.");
        }

        // SmtpServer consumed either the blank separator or the final header's line ending.
        Span<byte> tail = stackalloc byte[2];
        buffer.Slice(buffer.Length - 2).CopyTo(tail);

        // RFC 5322 permits the separator to be omitted when there is no body.
        var suffix = tail.SequenceEqual("\r\n"u8) ? "\r\n"u8 : "\r\n\r\n"u8;
        var restored = new byte[checked((int)buffer.Length + suffix.Length)];
        buffer.CopyTo(restored);
        suffix.CopyTo(restored.AsSpan((int)buffer.Length));

        ValidateHeaders(restored);

        return (restored, ReadOnlySequence<byte>.Empty, false);
    }

    /// <summary>
    /// Validates header framing before passing it to the permissive MIME parser.
    /// </summary>
    /// <param name="headers">The header section including its terminating blank line.</param>
    private static void ValidateHeaders(ReadOnlySpan<byte> headers)
    {
        var seenField = false;
        while (!headers.IsEmpty)
        {
            var end = headers.IndexOf("\r\n"u8);
            if (end < 0)
            {
                throw new FormatException("The message contains an unterminated header line.");
            }

            var line = headers[..end];
            headers = headers[(end + 2)..];
            if (line.IsEmpty)
            {
                if (!seenField || !headers.IsEmpty)
                {
                    throw new FormatException("The message contains an invalid header/body separator.");
                }

                return;
            }

            if (line.ContainsAny((byte)'\r', (byte)'\n', (byte)0))
            {
                throw new FormatException("The message contains invalid header line framing.");
            }

            if (line[0] is (byte)' ' or (byte)'\t')
            {
                if (!seenField)
                {
                    throw new FormatException("The message starts with an orphaned header continuation.");
                }

                continue;
            }

            var colon = line.IndexOf((byte)':');
            if (colon <= 0)
            {
                throw new FormatException("The message contains an invalid header field.");
            }

            if (line[..colon].ContainsAnyExceptInRange((byte)33, (byte)126))
            {
                throw new FormatException("The message contains an invalid header field name.");
            }

            seenField = true;
        }

        throw new FormatException("The message has no header/body separator.");
    }
}