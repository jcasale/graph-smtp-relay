namespace GraphSmtpRelay.Services.Worker;

using System.Buffers;

using Azure.Identity;

using GraphSmtpRelay.Services.Worker.Extensions;

using Microsoft.Graph;
using Microsoft.Graph.Models.ODataErrors;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;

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

        var sender = transaction.From.AsAddress();

        string messageId;
        MemoryStream content;
        try
        {
            var message = await RawMimeMessage.LoadAsync(buffer, cancellationToken);
            messageId = message.Headers.ReconcileWithEnvelope(transaction);
            content = await message.EncodeAsync(cancellationToken);
        }
        catch (FormatException e)
        {
            LogInvalidMimeMessage(_logger, e, context.SessionId, sender);

            return SmtpResponses.InvalidMimeMessage;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogMessagePreparationFailedUnexpectedly(_logger, e, context.SessionId, sender);

            return SmtpResponses.TemporaryFailure;
        }

        try
        {
            var request = _graphClient.Users[sender].SendMail.ToPostRequestInformation(new());
            request.Headers.Remove(ContentTypeHeader);
            request.SetStreamContent(content, MimeContentType);

            await _graphClient.RequestAdapter.SendNoContentAsync(request, ErrorMapping, cancellationToken);
        }
        catch (ODataError e)
        {
            LogGraphRejected(_logger, e, messageId, sender, e.ResponseStatusCode, e.Error?.Code);

            return MapError(e);
        }
        catch (ApiException e)
        {
            // Kiota throws a bare API exception when a failure response has no error body it can deserialize, such as a gateway error.
            LogGraphFailedWithoutErrorBody(_logger, e, messageId, sender, e.ResponseStatusCode);

            return MapStatusCode(e.ResponseStatusCode);
        }
        catch (AuthenticationFailedException e)
        {
            LogRelayFailed(_logger, e, messageId, sender);

            return SmtpResponses.TemporaryAuthenticationFailure;
        }
        catch (HttpRequestException e)
        {
            LogRelayFailed(_logger, e, messageId, sender);

            return SmtpResponses.TemporaryNetworkFailure;
        }
        catch (OperationCanceledException e) when (!cancellationToken.IsCancellationRequested)
        {
            LogRelayFailed(_logger, e, messageId, sender);

            return SmtpResponses.TemporaryNetworkFailure;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Reports any other failure as temporary, so the client queues and retries instead of losing the session or bouncing the message.
            LogRelayFailedUnexpectedly(_logger, e, messageId, sender);

            return SmtpResponses.TemporaryFailure;
        }
        finally
        {
            await content.DisposeAsync();
        }

        LogMessageRelayed(_logger, messageId, sender);

        return SmtpResponse.Ok;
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