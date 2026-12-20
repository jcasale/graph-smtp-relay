namespace GraphSmtpRelay.Services.Worker.Tests;

using System.Buffers;
using System.Text;

using GraphSmtpRelay.Services.Worker.Extensions;

using MimeKit;

using Moq;

using SmtpServer;
using SmtpServer.Mail;

/// <summary>
/// Verifies that relaying MIME messages rewrites the top-level headers without serializing the body.
/// </summary>
[TestClass]
public sealed class RawMimeMessageTests
{
    private const string Sender = "sender@example.com";
    private const string Recipient = "first@example.com";
    private const string BlindRecipient = "blind@example.com";
    private const string OriginalHeaders =
        "From: old@example.com\r\n"
        + "To: first@example.com, stranger@example.com\r\n"
        + "Message-ID: <test@example.com>\r\n"
        + "MIME-Version: 1.0\r\n"
        + "Content-Type: multipart/mixed;\r\n\tboundary=example\r\n"
        + "X-Custom:  untouched\r\n"
        + "\r\n";

    /// <summary>
    /// Gets the test context used to observe test cancellation.
    /// </summary>
    public required TestContext TestContext { get; init; }

    /// <summary>
    /// Tests body preservation, including empty bodies, final CRLF restoration, multipart boundaries and opaque bytes.
    /// </summary>
    /// <param name="bodyText">The original body in Latin-1, including any final CRLF.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    [DataRow("")]
    [DataRow("\r\n")]
    [DataRow("a\r\n")]
    [DataRow("ab\r\n\r\n")]
    [DataRow("abc\r\n\r\n\r\n")]
    [DataRow("quoted=\r\nprintable\r\n")]
    [DataRow("--example\r\nContent-Type: text/plain\r\n\r\nHello\r\n--example--\r\nEpilogue\r\n")]
    [DataRow(".unstuffed\r\n\u0000\u00ff\u00e9\n\r\n")]
    public async Task GivenDataBody_WhenRewritten_ThenOriginalBodyIsPreserved(string bodyText)
    {
        var cancellationToken = TestContext.CancellationToken;
        var body = Encoding.Latin1.GetBytes(bodyText);
        var original = Encoding.ASCII.GetBytes(OriginalHeaders).Concat(body).ToArray();
        var wireBuffer = original.AsMemory(0, original.Length - 2);
        var transaction = CreateTransaction();

        // Exercise every base64 carry alignment and separators crossing sequence segments.
        for (var segmentSize = 1; segmentSize <= 7; segmentSize++)
        {
            var message = await RawMimeMessage.LoadAsync(CreateSequence(wireBuffer, segmentSize), cancellationToken);
            var messageId = message.Headers.ReconcileWithEnvelope(transaction);
            await using var encoded = await message.EncodeAsync(cancellationToken);
            var relayed = Convert.FromBase64String(Encoding.ASCII.GetString(encoded.ToArray()));
            var separator = relayed.AsSpan().IndexOf("\r\n\r\n"u8);

            Assert.IsGreaterThanOrEqualTo(0, separator);
            Assert.AreEqual("test@example.com", messageId, StringComparer.Ordinal);
            Assert.AreSequenceEqual(body, relayed[(separator + 4)..]);

            var headers = Encoding.ASCII.GetString(relayed, 0, separator + 4);
            Assert.Contains("Content-Type: multipart/mixed;\r\n\tboundary=example\r\n", headers, StringComparison.Ordinal);
            Assert.Contains("X-Custom:  untouched\r\n", headers, StringComparison.Ordinal);
            Assert.Contains("From: sender@example.com\r\n", headers, StringComparison.Ordinal);
            Assert.Contains("To: first@example.com\r\n", headers, StringComparison.Ordinal);
            Assert.Contains("Bcc: blind@example.com\r\n", headers, StringComparison.Ordinal);
            Assert.DoesNotContain("stranger@example.com", headers, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Verifies that malformed header framing does not get mistaken for MIME content.
    /// </summary>
    /// <param name="data">The invalid SMTP DATA callback content.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    [DataRow("")]
    [DataRow("Bad Field: value")]
    [DataRow("From: old@example.com\n")]
    [DataRow("From: old@example.com\n\nbody\r\n\r\ncontent")]
    [DataRow("From: old@example.com\r")]
    [DataRow("From: old@example.com\r\nInvalid header")]
    [DataRow("\tOrphaned continuation\r\n\r\nbody")]
    public async Task GivenInvalidHeaderFraming_WhenLoaded_ThenFormatExceptionIsThrown(string data)
    {
        var buffer = new ReadOnlySequence<byte>(Encoding.ASCII.GetBytes(data));

        await Assert.ThrowsExactlyAsync<FormatException>(() => RawMimeMessage.LoadAsync(buffer, TestContext.CancellationToken));
    }

    /// <summary>
    /// Verifies duplicate address fields cannot leave unauthorized recipients or senders behind.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenDuplicateAddressHeaders_WhenReconciled_ThenOnlyEnvelopeAddressesRemain()
    {
        const string raw =
            "From: old@example.com\r\nFrom: sender@example.com\r\n"
            + "To: first@example.com\r\nTo: stranger@example.com\r\n"
            + "Sender: old@example.com\r\nSender: sender@example.com\r\n\r\nbody";
        var message = await RawMimeMessage.LoadAsync(new(Encoding.ASCII.GetBytes(raw)), TestContext.CancellationToken);

        message.Headers.ReconcileWithEnvelope(CreateTransaction());

        Assert.HasCount(1, message.Headers.Where(header => header.Id == HeaderId.From).ToArray());
        Assert.HasCount(1, message.Headers.Where(header => header.Id == HeaderId.To).ToArray());
        Assert.IsFalse(message.Headers.Contains(HeaderId.Sender));
        Assert.AreEqual(Sender, message.Headers[HeaderId.From], StringComparer.Ordinal);
        Assert.AreEqual(Recipient, message.Headers[HeaderId.To], StringComparer.Ordinal);
        Assert.AreEqual(BlindRecipient, message.Headers[HeaderId.Bcc], StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that resent-message routing is rejected instead of bypassing envelope reconciliation.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenResentHeaders_WhenReconciled_ThenFormatExceptionIsThrown()
    {
        const string raw = "From: old@example.com\r\nResent-To: stranger@example.com\r\n\r\nbody";
        var message = await RawMimeMessage.LoadAsync(new(Encoding.ASCII.GetBytes(raw)), TestContext.CancellationToken);

        Assert.ThrowsExactly<FormatException>(() => message.Headers.ReconcileWithEnvelope(CreateTransaction()));
    }

    /// <summary>
    /// Verifies cancellation is observed before parsing any data.
    /// </summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenCancellation_WhenLoaded_ThenCancellationPropagates()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => RawMimeMessage.LoadAsync(ReadOnlySequence<byte>.Empty, source.Token));
    }

    /// <summary>
    /// Verifies that a header-only message is accepted with or without an explicit header/body separator.
    /// </summary>
    /// <param name="data">The SMTP DATA callback content.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [TestMethod]
    [DataRow("From: old@example.com")]
    [DataRow("From: old@example.com\r\n")]
    public async Task GivenHeaderOnlyMessage_WhenLoaded_ThenHeadersAreParsed(string data)
    {
        var buffer = new ReadOnlySequence<byte>(Encoding.ASCII.GetBytes(data));

        var message = await RawMimeMessage.LoadAsync(buffer, TestContext.CancellationToken);

        Assert.HasCount(1, message.Headers);
        Assert.AreEqual("old@example.com", message.Headers[HeaderId.From], StringComparer.Ordinal);
    }

    /// <summary>
    /// Creates an SMTP transaction with a visible and a blind recipient.
    /// </summary>
    /// <returns>The transaction.</returns>
    private static IMessageTransaction CreateTransaction()
    {
        var transaction = new Mock<IMessageTransaction>();
        transaction.SetupGet(item => item.From).Returns(new Mailbox(Sender));
        transaction.SetupGet(item => item.To).Returns([new Mailbox(Recipient), new Mailbox(BlindRecipient)]);

        return transaction.Object;
    }

    /// <summary>
    /// Divides a byte buffer into a segmented sequence without copying its contents.
    /// </summary>
    /// <param name="buffer">The buffer to divide.</param>
    /// <param name="segmentSize">The number of bytes per segment.</param>
    /// <returns>A segmented read-only sequence.</returns>
    private static ReadOnlySequence<byte> CreateSequence(ReadOnlyMemory<byte> buffer, int segmentSize)
    {
        var first = new Segment(buffer[..Math.Min(buffer.Length, segmentSize)]);
        var last = first;
        buffer = buffer[first.Memory.Length..];

        while (!buffer.IsEmpty)
        {
            var length = Math.Min(segmentSize, buffer.Length);
            last = last.Append(buffer[..length]);
            buffer = buffer[length..];
        }

        return new(first, 0, last, last.Memory.Length);
    }

    /// <summary>
    /// Represents a segment in a test sequence.
    /// </summary>
    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Segment"/> class.
        /// </summary>
        /// <param name="memory">The memory held by the segment.</param>
        public Segment(ReadOnlyMemory<byte> memory) => Memory = memory;

        /// <summary>
        /// Appends a segment and sets its running index.
        /// </summary>
        /// <param name="memory">The memory held by the appended segment.</param>
        /// <returns>The appended segment.</returns>
        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var segment = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = segment;

            return segment;
        }
    }
}