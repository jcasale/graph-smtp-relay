namespace GraphSmtpRelay.Services.Worker;

using MimeKit;
using MimeKit.Utils;

using SmtpServer;
using SmtpServer.Mail;

/// <summary>
/// Represents a set of extension members for reconciling a <see cref="MimeMessage"/> with its SMTP envelope.
/// </summary>
internal static class MimeMessageExtensions
{
    /// <summary>
    /// Provides extension members for a <see cref="MimeMessage"/>.
    /// </summary>
    /// <param name="message">The MIME message to reconcile.</param>
    extension(MimeMessage message)
    {
        /// <summary>
        /// Rewrites the sender and recipient headers of the message so they state exactly the sender and recipients of the SMTP envelope.
        /// </summary>
        /// <remarks>
        ///   Microsoft Graph doesn't use the SMTP envelope, so the headers are updated to match it before the message is sent:
        ///   <list type="bullet">
        ///     <item>
        ///       <description>
        ///         Sets the <c>From</c> header to the envelope sender, unless it already shows only that address.
        ///       </description>
        ///     </item>
        ///     <item>
        ///       <description>
        ///         Removes the <c>Sender</c> header if it names someone other than the envelope sender.
        ///       </description>
        ///     </item>
        ///     <item>
        ///       <description>
        ///         Removes any address from <c>To</c>, <c>Cc</c>, and <c>Bcc</c> that isn't an envelope recipient, drops duplicates, and expands groups into their addresses.
        ///       </description>
        ///     </item>
        ///     <item>
        ///       <description>
        ///         Adds any envelope recipient that's still missing to <c>Bcc</c>.
        ///       </description>
        ///     </item>
        ///     <item>
        ///       <description>
        ///         Adds a <c>Message-ID</c> header in the sender's domain if the message doesn't have one, so it can be traced after it's sent.
        ///       </description>
        ///     </item>
        ///   </list>
        ///   Headers that already match the envelope aren't changed.
        /// </remarks>
        /// <param name="transaction">The SMTP transaction that holds the envelope.</param>
        public void ReconcileWithEnvelope(IMessageTransaction transaction)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(transaction);

            var envelopeSender = transaction.From.AsAddress();

            ReconcileSender(message, envelopeSender);
            ReconcileRecipients(message, transaction.To);
            EnsureMessageId(message, envelopeSender);
        }
    }

    /// <summary>
    /// Determines whether two email addresses are equal, ignoring case.
    /// </summary>
    /// <param name="left">The first address.</param>
    /// <param name="right">The second address.</param>
    /// <returns><see langword="true"/> when the addresses are equal; otherwise, <see langword="false"/>.</returns>
    private static bool AddressEquals(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Generates a <c>Message-ID</c> header in the domain of the envelope sender when the message does not have one.
    /// </summary>
    /// <param name="message">The MIME message to update.</param>
    /// <param name="envelopeSender">The address of the envelope sender.</param>
    private static void EnsureMessageId(MimeMessage message, string envelopeSender)
    {
        if (!string.IsNullOrWhiteSpace(message.MessageId))
        {
            return;
        }

        var domain = envelopeSender[(envelopeSender.LastIndexOf('@', StringComparison.Ordinal) + 1)..];

        message.MessageId = MimeUtils.GenerateMessageId(domain);
    }

    /// <summary>
    /// Rewrites the recipient headers of the message so their union is exactly the envelope recipients.
    /// </summary>
    /// <param name="message">The MIME message to reconcile.</param>
    /// <param name="envelopeRecipients">The recipients of the SMTP envelope.</param>
    private static void ReconcileRecipients(MimeMessage message, IEnumerable<IMailbox> envelopeRecipients)
    {
        var envelope = envelopeRecipients
            .Select(mailbox => mailbox.AsAddress())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var envelopeSet = envelope.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        RetainEnvelopeRecipients(message.To, envelopeSet, retained);
        RetainEnvelopeRecipients(message.Cc, envelopeSet, retained);
        RetainEnvelopeRecipients(message.Bcc, envelopeSet, retained);

        var missing = envelope
            .Where(address => !retained.Contains(address))
            .Select(address => new MailboxAddress(string.Empty, address))
            .ToList();

        if (missing.Count > 0)
        {
            message.Bcc.AddRange(missing);
        }
    }

    /// <summary>
    /// Rewrites the <c>From</c> and <c>Sender</c> headers of the message so they state only the envelope sender.
    /// </summary>
    /// <param name="message">The MIME message to reconcile.</param>
    /// <param name="envelopeSender">The address of the envelope sender.</param>
    private static void ReconcileSender(MimeMessage message, string envelopeSender)
    {
        if (message.From is not [MailboxAddress from] || !AddressEquals(from.Address, envelopeSender))
        {
            // Keeps the display name of a matching mailbox when the header holds other mailboxes or groups as well.
            var match = message.From.Mailboxes.FirstOrDefault(mailbox => AddressEquals(mailbox.Address, envelopeSender));

            message.From.Clear();
            message.From.Add(match ?? new MailboxAddress(string.Empty, envelopeSender));
        }

        if (message.Sender is not null && !AddressEquals(message.Sender.Address, envelopeSender))
        {
            message.Sender = null;
        }
    }

    /// <summary>
    /// Rewrites a recipient list so it keeps only the envelope recipients that no earlier list retained, flattening any groups.
    /// </summary>
    /// <param name="list">The recipient list to rewrite.</param>
    /// <param name="envelope">The addresses of the envelope recipients.</param>
    /// <param name="retained">The addresses retained so far, which is updated with the addresses this list retains.</param>
    private static void RetainEnvelopeRecipients(InternetAddressList list, HashSet<string> envelope, HashSet<string> retained)
    {
        var mailboxes = new List<MailboxAddress>();
        foreach (var mailbox in list.Mailboxes)
        {
            if (envelope.Contains(mailbox.Address) && retained.Add(mailbox.Address))
            {
                mailboxes.Add(mailbox);
            }
        }

        // Leaves a list that already agrees with the envelope untouched, so its header keeps its original bytes.
        if (list.SequenceEqual(mailboxes, ReferenceEqualityComparer.Instance))
        {
            return;
        }

        list.Clear();
        list.AddRange(mailboxes);
    }
}