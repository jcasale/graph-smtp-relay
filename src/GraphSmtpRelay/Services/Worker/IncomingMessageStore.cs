namespace GraphSmtpRelay.Services.Worker;

using System.Buffers;
using System.IO.Pipelines;
using System.Text;

using Azure.Identity;

using Microsoft.Graph;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;

using MimeKit;

using SmtpServer;
using SmtpServer.Mail;
using SmtpServer.Protocol;
using SmtpServer.Storage;

using static GraphSmtpRelay.Services.Worker.Logging.IncomingMessageStoreLog;

/// <summary>
/// Represents a message store that implements the relay for sending emails with Exchange Online using the Microsoft Graph API.
/// </summary>
public sealed class IncomingMessageStore : MessageStore
{
    private const string ContentTypeHeader = "Content-Type";
    private const string MimeContentErrorCodePrefix = "ErrorMimeContent";
    private const string MimeContentType = "text/plain";

    private static readonly Dictionary<string, ParsableFactory<IParsable>> ErrorMapping = new(StringComparer.OrdinalIgnoreCase)
    {
        { "XXX", ODataError.CreateFromDiscriminatorValue }
    };

    private readonly ILogger<IncomingMessageStore> _logger;
    private readonly GraphServiceClient _graphClient;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomingMessageStore"/> class.
    /// </summary>
    /// <param name="logger">The logger used to record the outcome of each relayed message.</param>
    /// <param name="graphClient">The Microsoft Graph client used to send the messages.</param>
    public IncomingMessageStore(ILogger<IncomingMessageStore> logger, GraphServiceClient graphClient)
    {
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(graphClient);

        _logger = logger;
        _graphClient = graphClient;
    }

    /// <summary>
    /// Reconciles the message with its SMTP envelope and sends it as the envelope sender through Microsoft Graph.
    /// </summary>
    /// <param name="context">The SMTP session context.</param>
    /// <param name="transaction">The SMTP transaction that holds the envelope.</param>
    /// <param name="buffer">The raw MIME message.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see cref="SmtpResponse.Ok"/> when Microsoft Graph accepted the message; otherwise, the response that describes the failure.</returns>
    public override async Task<SmtpResponse> SaveAsync(ISessionContext context, IMessageTransaction transaction, ReadOnlySequence<byte> buffer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(transaction);

        if (IsNullReversePath(transaction.From))
        {
            LogNullReversePath(_logger, context.SessionId);

            return SmtpResponses.InvalidSender;
        }

        MimeMessage message;
        try
        {
            await using var stream = PipeReader.Create(buffer).AsStream();

            message = await MimeMessage.LoadAsync(stream, cancellationToken);
        }
        catch (FormatException ex)
        {
            LogInvalidMimeMessage(_logger, ex, context.SessionId);

            return SmtpResponses.InvalidMimeMessage;
        }

        using (message)
        {
            message.ReconcileWithEnvelope(transaction);

            var sender = message.From.Mailboxes.Single().Address;

            try
            {
                await using var content = await EncodeAsync(message, cancellationToken);

                var request = _graphClient.Users[sender].SendMail.ToPostRequestInformation(new());
                request.Headers.Remove(ContentTypeHeader);
                request.SetStreamContent(content, MimeContentType);

                await _graphClient.RequestAdapter.SendNoContentAsync(request, ErrorMapping, cancellationToken);
            }
            catch (ODataError ex)
            {
                LogGraphRejected(_logger, ex, message.MessageId, sender, ex.ResponseStatusCode, ex.Error?.Code);

                return MapError(ex);
            }
            catch (ApiException ex)
            {
                // Kiota throws a bare API exception when a failure response has no error body it can deserialize, such as a gateway error.
                LogGraphFailedWithoutErrorBody(_logger, ex, message.MessageId, sender, ex.ResponseStatusCode);

                return MapStatusCode(ex.ResponseStatusCode);
            }
            catch (AuthenticationFailedException ex)
            {
                LogRelayFailed(_logger, ex, message.MessageId, sender);

                return SmtpResponses.TemporaryAuthenticationFailure;
            }
            catch (HttpRequestException ex)
            {
                LogRelayFailed(_logger, ex, message.MessageId, sender);

                return SmtpResponses.TemporaryNetworkFailure;
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                LogRelayFailed(_logger, ex, message.MessageId, sender);

                return SmtpResponses.TemporaryNetworkFailure;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Reports any other failure as temporary, so the client queues and retries instead of losing the session or bouncing the message.
                LogRelayFailedUnexpectedly(_logger, ex, message.MessageId, sender);

                return SmtpResponses.TemporaryFailure;
            }

            LogMessageRelayed(_logger, message.MessageId, sender);

            return SmtpResponse.Ok;
        }
    }

    /// <summary>
    /// Serializes the message and encodes it as base64, which is the request body Microsoft Graph expects for a MIME message.
    /// </summary>
    /// <param name="message">The MIME message to encode.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A stream that contains the base64-encoded message.</returns>
    private static async Task<MemoryStream> EncodeAsync(MimeMessage message, CancellationToken cancellationToken)
    {
        // Exchange Online corrupts quoted-printable content without CRLF line endings, but MimeKit defaults to the line ending of the host.
        var options = FormatOptions.Default.Clone();
        options.NewLineFormat = NewLineFormat.Dos;

        using var mime = new MemoryStream();
        await message.WriteToAsync(options, mime, cancellationToken);

        var base64 = Convert.ToBase64String(mime.GetBuffer(), 0, (int)mime.Length);

        return new(Encoding.ASCII.GetBytes(base64));
    }

    /// <summary>
    /// Determines whether the envelope sender is the null reverse-path, which Microsoft Graph cannot send as.
    /// </summary>
    /// <param name="mailbox">The envelope sender.</param>
    /// <returns><see langword="true"/> when the envelope sender is the null reverse-path; otherwise, <see langword="false"/>.</returns>
    private static bool IsNullReversePath(IMailbox? mailbox) =>
        mailbox is null || string.IsNullOrEmpty(mailbox.User) || string.IsNullOrEmpty(mailbox.Host);

    /// <summary>
    /// Maps an error returned by Microsoft Graph to the SMTP response that describes it.
    /// </summary>
    /// <param name="error">The error returned by Microsoft Graph.</param>
    /// <returns>The SMTP response that describes the error.</returns>
    private static SmtpResponse MapError(ODataError error)
    {
        var code = error.Error?.Code;

        if (code?.StartsWith(MimeContentErrorCodePrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            return SmtpResponses.InvalidMimeMessage;
        }

        if (string.Equals(code, "ErrorInvalidRecipients", StringComparison.OrdinalIgnoreCase))
        {
            return SmtpResponses.InvalidRecipients;
        }

        if (string.Equals(code, "ErrorMessageSizeExceeded", StringComparison.OrdinalIgnoreCase))
        {
            return SmtpResponses.MessageTooLarge;
        }

        return MapStatusCode(error.ResponseStatusCode);
    }

    /// <summary>
    /// Maps the HTTP status code of a failure response from Microsoft Graph to the SMTP response that describes it.
    /// </summary>
    /// <param name="statusCode">The HTTP status code of the failure response.</param>
    /// <returns>The SMTP response that describes the failure.</returns>
    private static SmtpResponse MapStatusCode(int statusCode) =>
        statusCode switch
        {
            401 => SmtpResponses.TemporaryAuthenticationFailure,
            403 => SmtpResponses.SenderNotPermitted,
            404 => SmtpResponses.SenderNotFound,
            413 => SmtpResponses.MessageTooLarge,
            429 => SmtpResponses.Throttled,
            >= 500 => SmtpResponses.TemporaryFailure,
            _ => SmtpResponses.MessageRejected
        };
}