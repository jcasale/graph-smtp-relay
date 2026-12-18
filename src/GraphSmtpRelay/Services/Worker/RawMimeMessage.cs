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
        // Serialize MIME headers with RFC-compliant CRLF line endings, regardless of the host operating system.
        var options = FormatOptions.Default.Clone();
        options.NewLineFormat = NewLineFormat.Dos;

        using var headerStream = new MemoryStream();
        await Headers.WriteToAsync(options, headerStream, cancellationToken);

        // HeaderList writes the blank separator itself when loaded with a complete header section.
        var headerLength = checked((int)headerStream.Length);
        var length = checked((int)(headerLength + _body.Length + (_restoreBodyTerminator ? 2L : 0L)));
        var encoded = GC.AllocateUninitializedArray<byte>(Base64.GetMaxEncodedToUtf8Length(length));
        var written = Encode(headerStream.GetBuffer().AsSpan(0, headerLength), _body, _restoreBodyTerminator, encoded, cancellationToken);

        return new(encoded, 0, written, false);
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

    /// <summary>
    /// Encodes all message segments without copying the body or allocating an intermediate base64 string.
    /// </summary>
    /// <param name="headers">The serialized header section.</param>
    /// <param name="body">The original body segments.</param>
    /// <param name="restoreBodyTerminator">Whether to restore the consumed CRLF in the body.</param>
    /// <param name="destination">The exactly sized base64 destination.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The number of base64 bytes written.</returns>
    private static int Encode(ReadOnlySpan<byte> headers, ReadOnlySequence<byte> body, bool restoreBodyTerminator, Span<byte> destination, CancellationToken cancellationToken)
    {
        Span<byte> remainder = stackalloc byte[3];
        var pending = 0;
        var written = 0;

        EncodeSegment(headers, remainder, ref pending, destination, ref written);
        foreach (var segment in body)
        {
            cancellationToken.ThrowIfCancellationRequested();

            EncodeSegment(segment.Span, remainder, ref pending, destination, ref written);
        }

        if (restoreBodyTerminator)
        {
            EncodeSegment("\r\n"u8, remainder, ref pending, destination, ref written);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (pending > 0)
        {
            written += EncodeBlock(remainder[..pending], destination[written..]);
        }

        if (written != destination.Length)
        {
            throw new InvalidOperationException("The encoded MIME length does not match its calculated length.");
        }

        return written;
    }

    /// <summary>
    /// Encodes complete triples and carries up to two bytes into the next segment.
    /// </summary>
    /// <param name="source">The current source segment.</param>
    /// <param name="remainder">The carry buffer.</param>
    /// <param name="pending">The number of pending bytes.</param>
    /// <param name="destination">The final base64 destination.</param>
    /// <param name="written">The number of output bytes written so far.</param>
    private static void EncodeSegment(ReadOnlySpan<byte> source, Span<byte> remainder, ref int pending, Span<byte> destination, ref int written)
    {
        if (pending > 0)
        {
            var take = Math.Min(3 - pending, source.Length);
            source[..take].CopyTo(remainder[pending..]);
            pending += take;
            source = source[take..];

            if (pending != 3)
            {
                return;
            }

            written += EncodeBlock(remainder, destination[written..]);
            pending = 0;
        }

        var complete = source.Length - (source.Length % 3);
        if (complete > 0)
        {
            written += EncodeBlock(source[..complete], destination[written..]);
        }

        source[complete..].CopyTo(remainder);
        pending = source.Length - complete;
    }

    /// <summary>
    /// Encodes a complete block, padding only the final partial block.
    /// </summary>
    /// <param name="source">The source bytes.</param>
    /// <param name="destination">The destination bytes.</param>
    /// <returns>The number of output bytes.</returns>
    private static int EncodeBlock(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var status = Base64.EncodeToUtf8(source, destination, out var consumed, out var written);
        if (status != OperationStatus.Done || consumed != source.Length)
        {
            throw new InvalidOperationException("Unable to encode the MIME message as base64.");
        }

        return written;
    }
}