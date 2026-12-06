namespace GraphSmtpRelay.Services.Worker;

/// <summary>
/// Represents the messages of the SMTP responses returned when relaying a message through Microsoft Graph fails.
/// </summary>
internal static class SmtpResponseMessages
{
    /// <summary>
    /// The message of the response returned when the message is not a valid MIME message.
    /// </summary>
    public const string InvalidMimeMessage = "5.6.0 Invalid MIME message.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph rejects one or more recipient addresses.
    /// </summary>
    public const string InvalidRecipients = "5.1.1 Invalid recipient address.";

    /// <summary>
    /// The message of the response returned when the message has no sender that Microsoft Graph can send as.
    /// </summary>
    public const string InvalidSender = "5.1.7 Invalid sender address.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph rejects the message for any other permanent reason.
    /// </summary>
    public const string MessageRejected = "5.0.0 Message rejected by Microsoft Graph.";

    /// <summary>
    /// The message of the response returned when the message exceeds the size limit of Microsoft Graph.
    /// </summary>
    public const string MessageTooLarge = "5.3.4 Message size exceeds limit.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph cannot find the mailbox of the sender.
    /// </summary>
    public const string SenderNotFound = "5.1.8 Sender mailbox not found.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph does not permit sending as the sender.
    /// </summary>
    public const string SenderNotPermitted = "5.7.1 Sender not permitted to send.";

    /// <summary>
    /// The message of the response returned when authenticating to Microsoft Graph fails.
    /// </summary>
    public const string TemporaryAuthenticationFailure = "4.7.0 Temporary authentication failure.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph fails with a server error.
    /// </summary>
    public const string TemporaryFailure = "4.3.0 Temporary Microsoft Graph failure.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph cannot be reached.
    /// </summary>
    public const string TemporaryNetworkFailure = "4.4.1 Microsoft Graph connection failure.";

    /// <summary>
    /// The message of the response returned when Microsoft Graph throttles the request.
    /// </summary>
    public const string Throttled = "4.3.2 Microsoft Graph throttled, try again later.";
}