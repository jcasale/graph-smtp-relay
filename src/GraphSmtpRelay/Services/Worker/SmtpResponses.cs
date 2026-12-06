namespace GraphSmtpRelay.Services.Worker;

using SmtpServer.Protocol;

/// <summary>
/// Represents the SMTP responses returned when relaying a message through Microsoft Graph fails.
/// </summary>
internal static class SmtpResponses
{
    /// <summary>
    /// The response returned when the message is not a valid MIME message.
    /// </summary>
    public static readonly SmtpResponse InvalidMimeMessage = new(SmtpReplyCode.TransactionFailed, SmtpResponseMessages.InvalidMimeMessage);

    /// <summary>
    /// The response returned when Microsoft Graph rejects one or more recipient addresses.
    /// </summary>
    public static readonly SmtpResponse InvalidRecipients = new(SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.InvalidRecipients);

    /// <summary>
    /// The response returned when the message has no sender that Microsoft Graph can send as.
    /// </summary>
    public static readonly SmtpResponse InvalidSender = new(SmtpReplyCode.MailboxNameNotAllowed, SmtpResponseMessages.InvalidSender);

    /// <summary>
    /// The response returned when Microsoft Graph rejects the message for any other permanent reason.
    /// </summary>
    public static readonly SmtpResponse MessageRejected = new(SmtpReplyCode.TransactionFailed, SmtpResponseMessages.MessageRejected);

    /// <summary>
    /// The response returned when the message exceeds the size limit of Microsoft Graph.
    /// </summary>
    public static readonly SmtpResponse MessageTooLarge = new(SmtpReplyCode.SizeLimitExceeded, SmtpResponseMessages.MessageTooLarge);

    /// <summary>
    /// The response returned when Microsoft Graph cannot find the mailbox of the sender.
    /// </summary>
    public static readonly SmtpResponse SenderNotFound = new(SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.SenderNotFound);

    /// <summary>
    /// The response returned when Microsoft Graph does not permit sending as the sender.
    /// </summary>
    public static readonly SmtpResponse SenderNotPermitted = new(SmtpReplyCode.MailboxUnavailable, SmtpResponseMessages.SenderNotPermitted);

    /// <summary>
    /// The response returned when authenticating to Microsoft Graph fails.
    /// </summary>
    public static readonly SmtpResponse TemporaryAuthenticationFailure = new(SmtpReplyCode.Aborted, SmtpResponseMessages.TemporaryAuthenticationFailure);

    /// <summary>
    /// The response returned when Microsoft Graph fails with a server error.
    /// </summary>
    public static readonly SmtpResponse TemporaryFailure = new(SmtpReplyCode.Aborted, SmtpResponseMessages.TemporaryFailure);

    /// <summary>
    /// The response returned when Microsoft Graph cannot be reached.
    /// </summary>
    public static readonly SmtpResponse TemporaryNetworkFailure = new(SmtpReplyCode.Aborted, SmtpResponseMessages.TemporaryNetworkFailure);

    /// <summary>
    /// The response returned when Microsoft Graph throttles the request.
    /// </summary>
    public static readonly SmtpResponse Throttled = new(SmtpReplyCode.Aborted, SmtpResponseMessages.Throttled);
}