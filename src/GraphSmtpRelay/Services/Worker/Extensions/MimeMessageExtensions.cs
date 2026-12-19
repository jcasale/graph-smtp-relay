namespace GraphSmtpRelay.Services.Worker.Extensions;

using System.Buffers;

using MimeKit;
using MimeKit.Utils;

using SmtpServer;
using SmtpServer.Mail;

/// <summary>
/// Provides envelope reconciliation for top-level MIME headers.
/// </summary>
internal static class MimeMessageExtensions
{
    // The comparer used to evaluate email address equality.
    private static readonly StringComparer AddressComparer = StringComparer.OrdinalIgnoreCase;

    // The byte values recognized as header whitespace.
    private static readonly SearchValues<byte> WhitespaceBytes = SearchValues.Create(" \t\r\n"u8);

    /// <summary>
    /// Provides extension members for a <see cref="MimeMessage"/>.
    /// </summary>
    /// <param name="message">The MIME message to reconcile.</param>
    extension(MimeMessage message)
    {
        /// <summary>
        /// Reconciles the message headers with the SMTP envelope.
        /// </summary>
        /// <param name="transaction">The SMTP transaction that holds the envelope.</param>
        /// <returns>The message identifier without angle brackets.</returns>
        /// <exception cref="FormatException">The message contains unsupported or ambiguous routing headers.</exception>
        internal string ReconcileWithEnvelope(IMessageTransaction transaction)
        {
            ArgumentNullException.ThrowIfNull(message);

            return message.Headers.ReconcileWithEnvelope(transaction);
        }
    }

    /// <summary>
    /// Provides extension members for a <see cref="HeaderList"/>.
    /// </summary>
    /// <param name="headers">The original top-level headers, including MIME content headers.</param>
    extension(HeaderList headers)
    {
        /// <summary>
        /// Reconciles only the top-level headers with the SMTP envelope.
        /// </summary>
        /// <param name="transaction">The SMTP transaction that holds the envelope.</param>
        /// <returns>The message identifier without angle brackets.</returns>
        /// <exception cref="FormatException">The message contains unsupported or ambiguous routing headers.</exception>
        internal string ReconcileWithEnvelope(IMessageTransaction transaction)
        {
            ArgumentNullException.ThrowIfNull(headers);
            ArgumentNullException.ThrowIfNull(transaction);

            // Resent routing fields can override the ordinary address headers in downstream mail software.
            if (headers.Any(header => header.Field.StartsWith("Resent-", StringComparison.OrdinalIgnoreCase)))
            {
                throw new FormatException("Resent message headers are not supported by this relay.");
            }

            var envelopeSender = transaction.From.AsAddress();
            ReconcileSender(headers, envelopeSender);
            ReconcileRecipients(headers, transaction.To);

            return GetOrCreateMessageId(headers, envelopeSender);
        }
    }

    /// <summary>
    /// Gets the existing message identifier or generates and assigns a new one if the existing identifier is missing or invalid.
    /// </summary>
    /// <param name="headers">The MIME headers that contain the message identifier.</param>
    /// <param name="envelopeSender">The SMTP envelope sender whose domain is used to generate a new message identifier.</param>
    /// <returns>The message identifier without the enclosing angle brackets.</returns>
    private static string GetOrCreateMessageId(HeaderList headers, string envelopeSender)
    {
        var existing = headers
            .Where(value => value.Id == HeaderId.MessageId)
            .ToArray();

        // Preserve an existing message identifier when exactly one is present.
        if (existing is [var header])
        {
            var value = header.RawValue;
            var messageId = MimeUtils.ParseMessageId(value, 0, value.Length);

            if (!string.IsNullOrWhiteSpace(messageId))
            {
                return messageId;
            }
        }

        // Generate a message identifier using the envelope sender's domain if available, otherwise the local machine's domain.
        var separatorIndex = envelopeSender.LastIndexOf('@', StringComparison.Ordinal);
        var generated = separatorIndex > 0 && separatorIndex < envelopeSender.Length - 1
            ? MimeUtils.GenerateMessageId(envelopeSender[(separatorIndex + 1)..])
            : MimeUtils.GenerateMessageId();

        headers.Replace(new(HeaderId.MessageId, $"<{generated}>"));

        return generated;
    }

    /// <summary>
    /// Determines whether a raw header value consists only of comments and folding whitespace.
    /// </summary>
    /// <param name="value">The raw header value, including its final line ending.</param>
    /// <returns><see langword="true"/> if the value contains only valid comments and folding whitespace; otherwise <see langword="false"/>.</returns>
    private static bool IsCommentOrWhitespaceOnly(ReadOnlySpan<byte> value)
    {
        if (value.EndsWith("\r\n"u8))
        {
            value = value[..^2];
        }

        var depth = 0;

        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];
            switch (current)
            {
                // Accept whitespace inside or outside a comment.
                case (byte)' ' or (byte)'\t':
                    break;

                // Validate and consume folding whitespace.
                case (byte)'\r':
                    if (!IsFoldingWhitespace(value, index))
                    {
                        return false;
                    }

                    index++;
                    break;

                // Open a new or nested comment.
                case (byte)'(':
                    depth++;
                    break;

                // Reject unmatched closing parentheses.
                case (byte)')':
                    if (depth == 0)
                    {
                        return false;
                    }

                    depth--;
                    break;

                // Validate and consume an escaped character.
                case (byte)'\\':
                    if (depth == 0 || !IsQuotedPair(value, index))
                    {
                        return false;
                    }

                    index++;
                    break;

                // Accept ordinary printable ASCII only within a comment.
                case >= (byte)'!' and <= (byte)'~':
                    if (depth == 0)
                    {
                        return false;
                    }

                    break;

                // Reject unsupported characters.
                default:
                    return false;
            }
        }

        // Ensure all opened comments have been closed.
        return depth == 0;
    }

    /// <summary>
    /// Determines whether the specified position begins a valid folding whitespace sequence.
    /// </summary>
    /// <param name="value">The raw header value.</param>
    /// <param name="index">The position of the carriage return.</param>
    /// <returns><see langword="true"/> if the folding whitespace sequence is valid; otherwise <see langword="false"/>.</returns>
    private static bool IsFoldingWhitespace(ReadOnlySpan<byte> value, int index) =>
        index + 2 < value.Length
        && value[index + 1] == (byte)'\n'
        && value[index + 2] is (byte)' ' or (byte)'\t';

    /// <summary>
    /// Determines whether a backslash precedes a valid escaped character.
    /// </summary>
    /// <param name="value">The raw header value.</param>
    /// <param name="index">The position of the backslash.</param>
    /// <returns><see langword="true"/> if the quoted-pair is valid; otherwise <see langword="false"/>.</returns>
    private static bool IsQuotedPair(ReadOnlySpan<byte> value, int index) =>
        index + 1 < value.Length
        && value[index + 1] is (byte)'\t' or (>= (byte)' ' and <= (byte)'~');

    /// <summary>
    /// Determines whether a single address header contains only the specified mailbox address.
    /// </summary>
    /// <param name="addresses">The parsed header addresses.</param>
    /// <param name="headerCount">The number of header occurrences.</param>
    /// <param name="address">The expected mailbox address.</param>
    /// <returns><see langword="true"/> if the header contains only the expected mailbox; otherwise <see langword="false"/>.</returns>
    private static bool IsSingleMailboxHeader(InternetAddressList addresses, int headerCount, string address) =>
        headerCount == 1
        && addresses is [MailboxAddress mailbox]
        && AddressComparer.Equals(mailbox.Address, address);

    /// <summary>
    /// Determines whether a raw header value contains only whitespace.
    /// </summary>
    /// <param name="value">The raw header value.</param>
    /// <returns><see langword="true"/> if the value contains only whitespace; otherwise <see langword="false"/>.</returns>
    private static bool IsWhitespaceOnly(ReadOnlySpan<byte> value) => !value.ContainsAnyExcept(WhitespaceBytes);

    /// <summary>
    /// Reads every occurrence of an address header, preserving the parsed mailbox display names.
    /// </summary>
    /// <param name="headers">The top-level headers.</param>
    /// <param name="id">The address header identifier.</param>
    /// <exception cref="FormatException">The address header contains invalid addresses.</exception>
    /// <returns>A tuple containing the address list and the header count.</returns>
    private static (InternetAddressList Addresses, int HeaderCount) ReadAddresses(HeaderList headers, HeaderId id)
    {
        var addresses = new InternetAddressList();
        var headerCount = 0;

        foreach (var header in headers)
        {
            if (header.Id != id)
            {
                continue;
            }

            headerCount++;

            // Ignore empty address headers.
            if (IsWhitespaceOnly(header.RawValue))
            {
                continue;
            }

            // Preserve the parsed addresses, including mailbox display names.
            if (InternetAddressList.TryParse(header.RawValue, out var result))
            {
                addresses.AddRange(result);

                continue;
            }

            // Permit a Bcc header containing only comments and whitespace.
            if (id == HeaderId.Bcc && IsCommentOrWhitespaceOnly(header.RawValue))
            {
                continue;
            }

            throw new FormatException($"The {header.Field} header contains invalid addresses.");
        }

        return (addresses, headerCount);
    }

    /// <summary>
    /// Reconciles a recipient header with the SMTP envelope.
    /// </summary>
    /// <param name="headers">The top-level MIME headers to reconcile.</param>
    /// <param name="headerId">The identifier of the recipient header to reconcile.</param>
    /// <param name="authorizedRecipients">The set of recipients authorized by the SMTP envelope.</param>
    /// <param name="retainedRecipients">The set of recipients already retained, updated with each newly retained recipient.</param>
    /// <param name="additionalRecipients">The envelope recipients to add if not already retained.</param>
    /// <exception cref="FormatException">The recipient header contains invalid addresses.</exception>
    /// <remarks>
    /// <para>
    /// Removes unauthorized and duplicate recipients, flattens address groups, and adds any specified envelope recipients not already retained.
    /// </para>
    /// <para>
    /// Preserves existing mailbox display names and retains the original header, including its raw formatting, when no changes are required.
    /// </para>
    /// </remarks>
    private static void ReconcileRecipientHeader(
        HeaderList headers,
        HeaderId headerId,
        HashSet<string> authorizedRecipients,
        HashSet<string> retainedRecipients,
        IEnumerable<string> additionalRecipients)
    {
        var (originalAddresses, headerCount) = ReadAddresses(headers, headerId);
        var reconciledAddresses = new InternetAddressList();

        // Retain authorized recipients that have not already been represented.
        foreach (var mailbox in originalAddresses.Mailboxes)
        {
            if (authorizedRecipients.Contains(mailbox.Address)
                && retainedRecipients.Add(mailbox.Address))
            {
                reconciledAddresses.Add(mailbox);
            }
        }

        // Include additional envelope recipients not represented by other headers.
        foreach (var address in additionalRecipients)
        {
            if (retainedRecipients.Add(address))
            {
                reconciledAddresses.Add(new MailboxAddress(string.Empty, address));
            }
        }

        // Preserve the original header and its raw formatting when unchanged.
        if (headerCount <= 1
            && originalAddresses.SequenceEqual(reconciledAddresses, ReferenceEqualityComparer.Instance))
        {
            return;
        }

        // Remove the header if no recipients remain.
        if (reconciledAddresses.Count == 0)
        {
            headers.RemoveAll(headerId);

            return;
        }

        headers.Replace(new(headerId, reconciledAddresses.ToString()));
    }

    /// <summary>
    /// Rewrites recipient headers so their union is exactly the envelope recipients.
    /// </summary>
    /// <param name="headers">The headers to reconcile.</param>
    /// <param name="envelopeRecipients">The SMTP envelope recipients.</param>
    private static void ReconcileRecipients(HeaderList headers, IEnumerable<IMailbox> envelopeRecipients)
    {
        var envelope = new List<string>();
        var envelopeSet = new HashSet<string>(AddressComparer);
        foreach (var mailbox in envelopeRecipients)
        {
            var address = mailbox.AsAddress();
            if (envelopeSet.Add(address))
            {
                envelope.Add(address);
            }
        }

        var retained = new HashSet<string>(AddressComparer);

        // Preserve recipient precedence in To, Cc and Bcc order.
        // Add envelope recipients not represented by the original headers to Bcc.
        ReconcileRecipientHeader(headers, HeaderId.To, envelopeSet, retained, []);
        ReconcileRecipientHeader(headers, HeaderId.Cc, envelopeSet, retained, []);
        ReconcileRecipientHeader(headers, HeaderId.Bcc, envelopeSet, retained, envelope);
    }

    /// <summary>
    /// Rewrites sender headers to represent only the envelope sender.
    /// </summary>
    /// <param name="headers">The headers to reconcile.</param>
    /// <param name="envelopeSender">The SMTP envelope sender.</param>
    private static void ReconcileSender(HeaderList headers, string envelopeSender)
    {
        var (fromAddresses, fromHeaderCount) = ReadAddresses(headers, HeaderId.From);
        if (!IsSingleMailboxHeader(fromAddresses, fromHeaderCount, envelopeSender))
        {
            var match = fromAddresses.Mailboxes.FirstOrDefault(candidate => AddressComparer.Equals(candidate.Address, envelopeSender));
            var replacement = match ?? new MailboxAddress(string.Empty, envelopeSender);
            headers.Replace(new(HeaderId.From, replacement.ToString()));
        }

        var (senderAddresses, senderHeaderCount) = ReadAddresses(headers, HeaderId.Sender);
        if (senderHeaderCount != 0 && !IsSingleMailboxHeader(senderAddresses, senderHeaderCount, envelopeSender))
        {
            headers.RemoveAll(HeaderId.Sender);
        }
    }
}