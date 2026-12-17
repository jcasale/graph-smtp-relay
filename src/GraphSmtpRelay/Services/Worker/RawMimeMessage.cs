namespace GraphSmtpRelay.Services.Worker;

using System.Buffers;
using System.Text;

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
    /// Serializes the headers, appends the unchanged body and base64-encodes the reconstructed message.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A read-only stream containing the unwrapped ASCII base64 representation.</returns>
    public async Task<MemoryStream> EncodeAsync(CancellationToken cancellationToken)
    {
        // Serialize MIME headers with RFC-compliant CRLF line endings, regardless of the host operating system.
        var options = FormatOptions.Default.Clone();
        options.NewLineFormat = NewLineFormat.Dos;

        using var mime = new MemoryStream();
        await Headers.WriteToAsync(options, mime, cancellationToken);

        // HeaderList writes the blank separator itself when loaded with a complete header section.
        // Append each original body segment without parsing or normalizing its content.
        foreach (var segment in _body)
        {
            await mime.WriteAsync(segment, cancellationToken);
        }

        // Restore the CRLF that SmtpServer consumed as part of the DATA terminator.
        if (_restoreBodyTerminator)
        {
            mime.Write("\r\n"u8);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var base64 = Convert.ToBase64String(mime.GetBuffer(), 0, checked((int)mime.Length));
        var encoded = Encoding.ASCII.GetBytes(base64);

        return new(encoded, writable: false);
    }

    /// <summary>
    /// Locates the MIME header/body boundary, including the special case of an empty DATA body.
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

        // SmtpServer consumes the final CRLF even if it is the blank header/body separator.
        if (buffer.Length < 2)
        {
            throw new FormatException("The message has no header/body separator.");
        }

        Span<byte> tail = stackalloc byte[2];
        buffer.Slice(buffer.Length - 2).CopyTo(tail);
        if (!tail.SequenceEqual("\r\n"u8))
        {
            throw new FormatException("The message has no header/body separator.");
        }

        var restored = new byte[checked((int)buffer.Length + 2)];
        buffer.CopyTo(restored);

        restored[^2] = (byte)'\r';
        restored[^1] = (byte)'\n';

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

            if (line.IndexOfAny((byte)'\r', (byte)'\n', (byte)0) >= 0)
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

            foreach (var value in line[..colon])
            {
                if (value is < 33 or > 126)
                {
                    throw new FormatException("The message contains an invalid header field name.");
                }
            }

            seenField = true;
        }

        throw new FormatException("The message has no header/body separator.");
    }
}