namespace GraphSmtpRelay.Services.Worker.Tests;

using System.Buffers;
using System.Globalization;
using System.Text;

using Azure.Identity;

using Common.Fixtures;

using Microsoft.Extensions.Logging;
using Microsoft.Graph;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;
using Microsoft.Kiota.Serialization.Json;

using MimeKit;

using Moq;

using SmtpServer;
using SmtpServer.Mail;
using SmtpServer.Protocol;

/// <summary>
/// Represents tests for relaying messages through Microsoft Graph with <see cref="IncomingMessageStore"/>.
/// </summary>
[TestClass]
public sealed class IncomingMessageStoreTests : TestLoggerBase
{
    private const string AuthenticationFailedMessage = "Authentication failed.";
    private const string BaseUrl = "https://graph.microsoft.com/v1.0";
    private const string ContentTypeHeader = "Content-Type";
    private const string EnvelopeSender = "sender@example.com";
    private const string FirstRecipient = "first@example.com";
    private const string HeaderSender = "spoofed@example.com";
    private const string MimeContentType = "text/plain";
    private const string SecondRecipient = "second@example.com";

    private static readonly CompositeFormat MessageTemplate = CompositeFormat.Parse(
        "From: {0}\r\n"
        + "{1}\r\n"
        + "Subject: Test\r\n"
        + "Message-ID: <test@example.com>\r\n"
        + "MIME-Version: 1.0\r\n"
        + "Content-Type: text/plain; charset=us-ascii\r\n"
        + "\r\n"
        + "Hello.");

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomingMessageStoreTests"/> class.
    /// </summary>
    /// <param name="testContext">The MSTest context for the running test.</param>
    public IncomingMessageStoreTests(TestContext testContext)
        : base(testContext)
    {
    }

    /// <summary>
    /// Gets a value containing each failure raised while calling Microsoft Graph and the message of the temporary response it maps to.
    /// </summary>
    private static IEnumerable<(Exception Exception, string ExpectedMessage)> RelayFailures =>
    [
        (new AuthenticationFailedException(AuthenticationFailedMessage), SmtpResponseMessages.TemporaryAuthenticationFailure),
        (new HttpRequestException(), SmtpResponseMessages.TemporaryNetworkFailure),

        // The HTTP client reports a request timeout as a cancellation the session did not request.
        (new TaskCanceledException(), SmtpResponseMessages.TemporaryNetworkFailure),
        (new InvalidOperationException(), SmtpResponseMessages.TemporaryFailure)
    ];

    /// <summary>
    /// Verifies that a comment-only <c>Bcc</c> header is preserved when all envelope recipients appear in <c>To</c>.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenCommentOnlyBccAndAllRecipientsVisible_WhenSaved_ThenBccCommentIsPreserved()
    {
        // Arrange
        const string comment = "(undisclosed recipients)";
        const string recipientHeaders = $"To: {FirstRecipient}\r\nBcc: {comment}";
        const SmtpReplyCode expectedReplyCode = SmtpReplyCode.Ok;
        const int expectedRequestCount = 1;
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeaders);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);
        using var relayed = DecodeRequest(requests.Single());
        var bccHeader = relayed.Headers[HeaderId.Bcc];
        var bcc = GetAddresses(relayed.Bcc);

        // Assert
        Assert.AreEqual(expectedReplyCode, response.ReplyCode);
        Assert.HasCount(expectedRequestCount, requests);
        Assert.AreEqual(comment, bccHeader, StringComparer.Ordinal);
        Assert.IsEmpty(bcc);
    }

    /// <summary>
    /// Verifies that an envelope recipient missing from the message headers is added to the <c>Bcc</c> header and survives the encoding of the relayed message.
    /// </summary>
    /// <param name="bccHeader">The optional comment-only <c>Bcc</c> header, including its leading line break.</param>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    [DataRow("")]
    [DataRow("\r\nBcc: (undisclosed recipients)")]
    [DataRow("\r\nBcc: (undisclosed (blind) recipients) (second comment)")]
    [DataRow("\r\nBcc: (undisclosed \\) recipients)")]
    [DataRow("\r\nBcc: (undisclosed\r\n\trecipients)")]
    public async Task GivenEnvelopeOnlyRecipient_WhenSaved_ThenRecipientIsAddedAsBcc(string bccHeader)
    {
        // Arrange
        const SmtpReplyCode expectedReplyCode = SmtpReplyCode.Ok;
        const int expectedRequestCount = 1;
        var recipientHeaders = $"To: {FirstRecipient}{bccHeader}";
        string[] expectedBcc = [SecondRecipient];
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient, SecondRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeaders);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);
        using var relayed = DecodeRequest(requests.Single());
        var bcc = GetAddresses(relayed.Bcc);

        // Assert
        Assert.AreEqual(expectedReplyCode, response.ReplyCode);
        Assert.HasCount(expectedRequestCount, requests);
        CollectionAssert.AreEqual(expectedBcc, bcc, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that an error code returned by Microsoft Graph is mapped to the matching SMTP response, and that any other error code is mapped by its status code.
    /// </summary>
    /// <param name="statusCode">The HTTP status code returned by Microsoft Graph.</param>
    /// <param name="errorCode">The error code returned by Microsoft Graph.</param>
    /// <param name="expectedReplyCode">The expected SMTP reply code.</param>
    /// <param name="expectedMessage">The expected SMTP reply message.</param>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    [DataRow(400, "ErrorMimeContentInvalidBase64String", SmtpReplyCode.TransactionFailed, SmtpResponseMessages.InvalidMimeMessage)]
    [DataRow(400, "ErrorInvalidRecipients", SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.InvalidRecipients)]
    [DataRow(400, "ErrorMessageSizeExceeded", SmtpReplyCode.SizeLimitExceeded, SmtpResponseMessages.MessageTooLarge)]
    [DataRow(403, "ErrorAccessDenied", SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.SenderNotPermitted)]
    public async Task GivenGraphError_WhenSaved_ThenMappedResponseIsReturned(int statusCode, string errorCode, SmtpReplyCode expectedReplyCode, string expectedMessage)
    {
        // Arrange
        const string recipientHeader = $"To: {FirstRecipient}";
        var error = new ODataError { ResponseStatusCode = statusCode, Error = new() { Code = errorCode } };
        var adapter = CreateAdapter(error);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeader);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(expectedReplyCode, response.ReplyCode);
        Assert.AreEqual(expectedMessage, response.Message, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a failure response without a readable error body is mapped by its status code to the matching SMTP response.
    /// </summary>
    /// <param name="statusCode">The HTTP status code of the failure response.</param>
    /// <param name="expectedReplyCode">The expected SMTP reply code.</param>
    /// <param name="expectedMessage">The expected SMTP reply message.</param>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    [DataRow(400, SmtpReplyCode.TransactionFailed, SmtpResponseMessages.MessageRejected)]
    [DataRow(401, SmtpReplyCode.Aborted, SmtpResponseMessages.TemporaryAuthenticationFailure)]
    [DataRow(403, SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.SenderNotPermitted)]
    [DataRow(404, SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.SenderNotFound)]
    [DataRow(413, SmtpReplyCode.SizeLimitExceeded, SmtpResponseMessages.MessageTooLarge)]
    [DataRow(429, SmtpReplyCode.Aborted, SmtpResponseMessages.Throttled)]
    [DataRow(500, SmtpReplyCode.Aborted, SmtpResponseMessages.TemporaryFailure)]
    [DataRow(503, SmtpReplyCode.Aborted, SmtpResponseMessages.TemporaryFailure)]
    public async Task GivenGraphFailsWithoutErrorBody_WhenSaved_ThenMappedResponseIsReturned(int statusCode, SmtpReplyCode expectedReplyCode, string expectedMessage)
    {
        // Arrange
        const string recipientHeader = $"To: {FirstRecipient}";
        var exception = new ApiException { ResponseStatusCode = statusCode };
        var adapter = CreateAdapter(exception);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeader);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(expectedReplyCode, response.ReplyCode);
        Assert.AreEqual(expectedMessage, response.Message, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a malformed <c>Bcc</c> header returns a permanent failure before sending a Graph request.
    /// </summary>
    /// <param name="comment">The invalid header value.</param>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    [DataRow("(unclosed comment")]
    [DataRow("(undisclosed recipients) >")]
    public async Task GivenInvalidBccComment_WhenSaved_ThenInvalidMimeMessageIsReturnedAndGraphIsNotCalled(string comment)
    {
        // Arrange
        const SmtpReplyCode expectedReplyCode = SmtpReplyCode.TransactionFailed;
        const string expectedMessage = SmtpResponseMessages.InvalidMimeMessage;
        var recipientHeaders = $"To: {FirstRecipient}\r\nBcc: {comment}";
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient, SecondRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeaders);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(expectedReplyCode, response.ReplyCode);
        Assert.AreEqual(expectedMessage, response.Message, StringComparer.Ordinal);
        Assert.IsEmpty(requests);
    }

    /// <summary>
    /// Verifies that a message that is not a valid MIME message is rejected without calling Microsoft Graph.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenInvalidMimeMessage_WhenSaved_ThenInvalidMimeMessageIsReturnedAndGraphIsNotCalled()
    {
        // Arrange
        const string expectedMessage = SmtpResponseMessages.InvalidMimeMessage;
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = ReadOnlySequence<byte>.Empty;

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(SmtpReplyCode.TransactionFailed, response.ReplyCode);
        Assert.AreEqual(expectedMessage, response.Message, StringComparer.Ordinal);
        Assert.IsEmpty(requests);
    }

    /// <summary>
    /// Verifies that a message with the null reverse-path is rejected without calling Microsoft Graph.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenNullReversePath_WhenSaved_ThenInvalidSenderIsReturnedAndGraphIsNotCalled()
    {
        // Arrange
        const string recipientHeader = $"To: {FirstRecipient}";
        const string expectedMessage = SmtpResponseMessages.InvalidSender;
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(Mailbox.Empty, FirstRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeader);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(SmtpReplyCode.MailboxNameNotAllowed, response.ReplyCode);
        Assert.AreEqual(expectedMessage, response.Message, StringComparer.Ordinal);
        Assert.IsEmpty(requests);
    }

    /// <summary>
    /// Verifies that relayed MIME headers use CRLF and the complete quoted-printable body is preserved.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenQuotedPrintableMessage_WhenSaved_ThenRelayedMimePreservesQuotedPrintableBody()
    {
        // Arrange
        const string lineEnding = "\r\n";
        const string headerSeparator = "\r\n\r\n";
        const string expectedBody = "<p>font-si=\r\nze</p>\r\n";
        const SmtpReplyCode expectedReplyCode = SmtpReplyCode.Ok;
        const int minimumSeparatorIndex = 0;
        const string mime =
            $"From: {EnvelopeSender}\r\n" +
            $"To: {FirstRecipient}\r\n" +
            "Subject: Test\r\n" +
            "Message-ID: <test@example.com>\r\n" +
            "MIME-Version: 1.0\r\n" +
            "Content-Type: text/html; charset=us-ascii\r\n" +
            "Content-Transfer-Encoding: quoted-printable" +
            headerSeparator +
            expectedBody;
        var headerSeparatorBytes = Encoding.ASCII.GetBytes(headerSeparator);
        var expectedBodyBytes = Encoding.ASCII.GetBytes(expectedBody);
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);

        // SmtpServer consumes the final CRLF as part of the DATA terminator.
        var buffer = new ReadOnlySequence<byte>(Encoding.ASCII.GetBytes(mime[..^lineEnding.Length]));

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);
        var content = Assert.IsInstanceOfType<MemoryStream>(requests.Single().Content);
        var relayed = Convert.FromBase64String(Encoding.ASCII.GetString(content.ToArray()));
        var separatorIndex = relayed.AsSpan().IndexOf(headerSeparatorBytes);
        Assert.IsGreaterThanOrEqualTo(minimumSeparatorIndex, separatorIndex);
        var headers = Encoding.ASCII.GetString(relayed.AsSpan(0, separatorIndex));
        var headersWithCrlf = headers.ReplaceLineEndings(lineEnding);
        var body = relayed[(separatorIndex + headerSeparatorBytes.Length)..];

        // Assert
        Assert.AreEqual(expectedReplyCode, response.ReplyCode);
        Assert.AreEqual(headersWithCrlf, headers, StringComparer.Ordinal);
        Assert.AreSequenceEqual(expectedBodyBytes, body);
    }

    /// <summary>
    /// Verifies that a failure while calling Microsoft Graph returns a temporary response, so the client queues and retries the message.
    /// </summary>
    /// <param name="exception">The exception raised while calling Microsoft Graph.</param>
    /// <param name="expectedMessage">The expected SMTP reply message.</param>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    [DynamicData(nameof(RelayFailures))]
    public async Task GivenRelayFailure_WhenSaved_ThenTemporaryResponseIsReturned(Exception exception, string expectedMessage)
    {
        // Arrange
        const string recipientHeader = $"To: {FirstRecipient}";
        var adapter = CreateAdapter(exception);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeader);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);

        // Assert
        Assert.AreEqual(SmtpReplyCode.Aborted, response.ReplyCode);
        Assert.AreEqual(expectedMessage, response.Message, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that cancelling the session propagates the cancellation instead of returning a response.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenSessionCancelled_WhenSaved_ThenCancellationPropagates()
    {
        // Arrange
        const string recipientHeader = $"To: {FirstRecipient}";
        using var cancellationTokenSource = new CancellationTokenSource();
        var adapter = CreateBaseAdapter();

        // Cancels the session while the request is in flight, so parsing and encoding complete and the cancellation reaches the catch filters.
        adapter
            .Setup(a => a.SendNoContentAsync(It.IsAny<RequestInformation>(), It.IsAny<Dictionary<string, ParsableFactory<IParsable>>>(), It.IsAny<CancellationToken>()))
            .Callback(cancellationTokenSource.Cancel)
            .ThrowsAsync(new OperationCanceledException(cancellationTokenSource.Token));
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = CreateBuffer(EnvelopeSender, recipientHeader);

        // Act and Assert
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, cancellationTokenSource.Token));
    }

    /// <summary>
    /// Verifies that a message whose <c>From</c> header differs from the envelope sender is reconciled to the envelope sender and posted as base64-encoded MIME to the send mail endpoint of the envelope sender.
    /// </summary>
    /// <returns>A task that represents the asynchronous test.</returns>
    [TestMethod]
    public async Task GivenValidMessage_WhenSaved_ThenRequestTargetsEnvelopeSenderSendMail()
    {
        // Arrange
        const string recipientHeader = $"To: {FirstRecipient}";
        const string expectedPath = $"/v1.0/users/{EnvelopeSender}/sendMail";
        string[] expectedContentType = [MimeContentType];
        string[] expectedFrom = [EnvelopeSender];
        List<RequestInformation> requests = [];
        var adapter = CreateAdapter(requests);
        using var graphClient = new GraphServiceClient(adapter.Object);
        var store = new IncomingMessageStore(LoggerFactory.CreateLogger<IncomingMessageStore>(), graphClient);
        var transaction = CreateTransaction(new Mailbox(EnvelopeSender), FirstRecipient);
        var buffer = CreateBuffer(HeaderSender, recipientHeader);

        // Act
        var response = await store.SaveAsync(Mock.Of<ISessionContext>(), transaction, buffer, TestContext.CancellationToken);
        var request = requests.Single();
        var path = Uri.UnescapeDataString(request.URI.AbsolutePath);
        var contentType = request.Headers[ContentTypeHeader].ToList();
        using var relayed = DecodeRequest(request);
        var from = GetAddresses(relayed.From);

        // Assert
        Assert.AreSame(SmtpResponse.Ok, response);
        Assert.AreEqual(Method.POST, request.HttpMethod);
        Assert.AreEqual(expectedPath, path, StringComparer.OrdinalIgnoreCase);
        CollectionAssert.AreEqual(expectedContentType, contentType, StringComparer.OrdinalIgnoreCase);
        CollectionAssert.AreEqual(expectedFrom, from, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Creates a request adapter mock that captures every request it sends.
    /// </summary>
    /// <param name="requests">The list that receives the sent requests.</param>
    /// <returns>The request adapter mock.</returns>
    private static Mock<IRequestAdapter> CreateAdapter(List<RequestInformation> requests)
    {
        var adapter = CreateBaseAdapter();
        adapter
            .Setup(a => a.SendNoContentAsync(Capture.In(requests), It.IsAny<Dictionary<string, ParsableFactory<IParsable>>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        return adapter;
    }

    /// <summary>
    /// Creates a request adapter mock that fails every request it sends with the given exception.
    /// </summary>
    /// <param name="exception">The exception to throw.</param>
    /// <returns>The request adapter mock.</returns>
    private static Mock<IRequestAdapter> CreateAdapter(Exception exception)
    {
        var adapter = CreateBaseAdapter();
        adapter
            .Setup(a => a.SendNoContentAsync(It.IsAny<RequestInformation>(), It.IsAny<Dictionary<string, ParsableFactory<IParsable>>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(exception);

        return adapter;
    }

    /// <summary>
    /// Creates a request adapter mock with the base URL and serialization the Microsoft Graph request builders need.
    /// </summary>
    /// <returns>The request adapter mock.</returns>
    private static Mock<IRequestAdapter> CreateBaseAdapter()
    {
        var adapter = new Mock<IRequestAdapter>();
        adapter.SetupProperty(a => a.BaseUrl, BaseUrl);
        adapter.SetupGet(a => a.SerializationWriterFactory).Returns(new JsonSerializationWriterFactory());

        return adapter;
    }

    /// <summary>
    /// Creates the raw MIME message buffer from the message template.
    /// </summary>
    /// <param name="from">The address of the <c>From</c> header.</param>
    /// <param name="header">The additional header line.</param>
    /// <returns>The raw MIME message.</returns>
    private static ReadOnlySequence<byte> CreateBuffer(string from, string header) =>
        new(Encoding.ASCII.GetBytes(string.Format(CultureInfo.InvariantCulture, MessageTemplate, from, header)));

    /// <summary>
    /// Creates an SMTP transaction with the given envelope sender and recipients.
    /// </summary>
    /// <param name="sender">The envelope sender.</param>
    /// <param name="recipients">The addresses of the envelope recipients.</param>
    /// <returns>The SMTP transaction.</returns>
    private static IMessageTransaction CreateTransaction(IMailbox sender, params string[] recipients)
    {
        var transaction = new Mock<IMessageTransaction>();
        transaction.SetupGet(t => t.From).Returns(sender);
        transaction.SetupGet(t => t.To).Returns([.. recipients.Select(IMailbox (recipient) => new Mailbox(recipient))]);

        return transaction.Object;
    }

    /// <summary>
    /// Decodes the base64-encoded MIME message sent in a request.
    /// </summary>
    /// <param name="request">The sent request.</param>
    /// <returns>The decoded message.</returns>
    private static MimeMessage DecodeRequest(RequestInformation request)
    {
        var content = Assert.IsInstanceOfType<MemoryStream>(request.Content);
        var base64 = Encoding.ASCII.GetString(content.ToArray());

        using var mime = new MemoryStream(Convert.FromBase64String(base64));

        return MimeMessage.Load(mime);
    }

    /// <summary>
    /// Gets the addresses of every mailbox in an address list.
    /// </summary>
    /// <param name="list">The address list.</param>
    /// <returns>The addresses.</returns>
    private static List<string> GetAddresses(InternetAddressList list) => [.. list.Mailboxes.Select(mailbox => mailbox.Address)];
}