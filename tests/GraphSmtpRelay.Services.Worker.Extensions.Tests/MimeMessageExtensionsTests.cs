namespace GraphSmtpRelay.Services.Worker.Extensions.Tests;

using GraphSmtpRelay.Services.Worker.Extensions;

using MimeKit;

using Moq;

using SmtpServer;
using SmtpServer.Mail;

/// <summary>
/// Represents tests for reconciling a <see cref="MimeMessage"/> with its SMTP envelope using <see cref="MimeMessageExtensions"/>.
/// </summary>
[TestClass]
public sealed class MimeMessageExtensionsTests
{
    private const string Bcc = "Bcc";
    private const string Cc = "Cc";
    private const string EnvelopeSender = "sender@example.com";
    private const string EnvelopeSenderDomainSuffix = "@example.com";
    private const string ExistingMessageId = "existing@example.org";
    private const string FirstRecipient = "first@example.com";
    private const string GroupName = "Recipients";
    private const string HeaderSender = "spoofed@example.com";
    private const string SecondRecipient = "second@example.com";
    private const string SenderDisplayName = "Example Sender";
    private const string Stranger = "stranger@example.com";
    private const string To = "To";
    private const string UpperCaseEnvelopeSender = "SENDER@EXAMPLE.COM";
    private const string UpperCaseFirstRecipient = "FIRST@EXAMPLE.COM";

    /// <summary>
    /// Verifies that envelope-only recipients keep their first spelling and order when case variants are present.
    /// </summary>
    [TestMethod]
    public void GivenCaseVariantEnvelopeRecipients_WhenReconciled_ThenBccKeepsFirstSpellingAndOrder()
    {
        // Arrange
        const string upperCaseSecondRecipient = "SECOND@EXAMPLE.COM";
        string[] expectedBcc = [SecondRecipient, UpperCaseFirstRecipient];
        using var message = CreateMessage(EnvelopeSender);
        var transaction = CreateTransaction(EnvelopeSender, SecondRecipient, UpperCaseFirstRecipient, upperCaseSecondRecipient, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var bcc = GetAddresses(message.Bcc);

        // Assert
        CollectionAssert.AreEqual(expectedBcc, bcc, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that duplicate recipients across the recipient headers are reduced to a single occurrence.
    /// </summary>
    [TestMethod]
    public void GivenDuplicateHeaderRecipients_WhenReconciled_ThenDuplicatesAreRemoved()
    {
        // Arrange
        string[] expected = [FirstRecipient];
        using var message = CreateMessage(EnvelopeSender);
        message.To.Add(MailboxAddress.Parse(FirstRecipient));
        message.Cc.Add(MailboxAddress.Parse(FirstRecipient));
        message.Bcc.Add(MailboxAddress.Parse(FirstRecipient));
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var recipients = GetRecipients(message);

        // Assert
        CollectionAssert.AreEqual(expected, recipients, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that an envelope recipient missing from every recipient header is added to the <c>Bcc</c> header, and that a header recipient matching an envelope recipient, ignoring case, stays in its header.
    /// </summary>
    [TestMethod]
    public void GivenEnvelopeOnlyRecipient_WhenReconciled_ThenRecipientIsAddedToBcc()
    {
        // Arrange
        string[] expectedTo = [FirstRecipient];
        string[] expectedBcc = [SecondRecipient];
        using var message = CreateMessage(EnvelopeSender);
        message.To.Add(MailboxAddress.Parse(UpperCaseFirstRecipient));
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient, SecondRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var to = GetAddresses(message.To);
        var bcc = GetAddresses(message.Bcc);

        // Assert
        CollectionAssert.AreEqual(expectedTo, to, StringComparer.OrdinalIgnoreCase);
        CollectionAssert.AreEqual(expectedBcc, bcc, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that a message with a <c>Message-ID</c> header keeps it.
    /// </summary>
    [TestMethod]
    public void GivenExistingMessageId_WhenReconciled_ThenMessageIdIsKept()
    {
        // Arrange
        using var message = CreateMessage(EnvelopeSender);
        message.MessageId = ExistingMessageId;
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);

        // Assert
        Assert.AreEqual(ExistingMessageId, message.MessageId, StringComparer.Ordinal);
    }

    /// <summary>
    /// Verifies that a <c>From</c> header that holds the envelope sender among other mailboxes keeps only the envelope sender mailbox with its display name.
    /// </summary>
    [TestMethod]
    public void GivenFromWithEnvelopeSenderAmongOthers_WhenReconciled_ThenOnlyMatchingMailboxIsKept()
    {
        // Arrange
        const int expectedCount = 1;
        using var message = CreateMessage(Stranger);
        message.From.Add(new MailboxAddress(SenderDisplayName, EnvelopeSender));
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var from = message.From.Mailboxes.ToList();

        // Assert
        Assert.HasCount(expectedCount, from);
        Assert.AreEqual(SenderDisplayName, from[0].Name, StringComparer.Ordinal);
        Assert.AreEqual(EnvelopeSender, from[0].Address, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that a group in a recipient header is expanded into the addresses of its members that are envelope recipients.
    /// </summary>
    [TestMethod]
    public void GivenGroupRecipient_WhenReconciled_ThenGroupIsExpandedToEnvelopeRecipients()
    {
        // Arrange
        string[] expected = [FirstRecipient];
        using var message = CreateMessage(EnvelopeSender);
        message.To.Add(new GroupAddress(GroupName, [MailboxAddress.Parse(FirstRecipient), MailboxAddress.Parse(Stranger)]));
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var to = GetAddresses(message.To);
        var groups = message.To.OfType<GroupAddress>().ToList();

        // Assert
        CollectionAssert.AreEqual(expected, to, StringComparer.OrdinalIgnoreCase);
        Assert.IsEmpty(groups);
    }

    /// <summary>
    /// Verifies that a <c>From</c> header that differs from the envelope sender is replaced with the envelope sender.
    /// </summary>
    [TestMethod]
    public void GivenHeaderFromDiffersFromEnvelope_WhenReconciled_ThenFromIsEnvelopeSender()
    {
        // Arrange
        string[] expected = [EnvelopeSender];
        using var message = CreateMessage(HeaderSender);
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var from = GetAddresses(message.From);

        // Assert
        CollectionAssert.AreEqual(expected, from, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that a <c>From</c> header that matches the envelope sender, ignoring case, keeps its display name.
    /// </summary>
    [TestMethod]
    public void GivenHeaderFromMatchesEnvelope_WhenReconciled_ThenDisplayNameIsKept()
    {
        // Arrange
        using var message = new MimeMessage();
        message.From.Add(new MailboxAddress(SenderDisplayName, UpperCaseEnvelopeSender));
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var from = message.From.Mailboxes.Single();

        // Assert
        Assert.AreEqual(SenderDisplayName, from.Name, StringComparer.Ordinal);
        Assert.AreEqual(EnvelopeSender, from.Address, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that a recipient header address that is not an envelope recipient is removed.
    /// </summary>
    /// <param name="header">The name of the recipient header that holds the address.</param>
    [TestMethod]
    [DataRow(To)]
    [DataRow(Cc)]
    [DataRow(Bcc)]
    public void GivenHeaderRecipientNotInEnvelope_WhenReconciled_ThenRecipientIsRemoved(string header)
    {
        // Arrange
        using var message = CreateMessage(EnvelopeSender);
        message.Headers.Add(header, Stranger);
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);
        var recipients = GetRecipients(message);

        // Assert
        Assert.DoesNotContain(Stranger, recipients, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that a <c>Sender</c> header that matches the envelope sender is kept.
    /// </summary>
    [TestMethod]
    public void GivenMatchingSenderHeader_WhenReconciled_ThenSenderIsKept()
    {
        // Arrange
        using var message = CreateMessage(EnvelopeSender);
        message.Sender = MailboxAddress.Parse(EnvelopeSender);
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);

        // Assert
        Assert.IsNotNull(message.Sender);
        Assert.AreEqual(EnvelopeSender, message.Sender.Address, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Verifies that a <c>Sender</c> header that differs from the envelope sender is removed.
    /// </summary>
    [TestMethod]
    public void GivenMismatchedSenderHeader_WhenReconciled_ThenSenderIsRemoved()
    {
        // Arrange
        using var message = CreateMessage(EnvelopeSender);
        message.Sender = MailboxAddress.Parse(HeaderSender);
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);

        // Assert
        Assert.IsNull(message.Sender);
    }

    /// <summary>
    /// Verifies that a message without a <c>Message-ID</c> header is given one in the domain of the envelope sender.
    /// </summary>
    [TestMethod]
    public void GivenMissingMessageId_WhenReconciled_ThenMessageIdIsGenerated()
    {
        // Arrange
        using var message = CreateMessage(EnvelopeSender);
        message.Headers.Remove(HeaderId.MessageId);
        var transaction = CreateTransaction(EnvelopeSender, FirstRecipient);

        // Act
        message.ReconcileWithEnvelope(transaction);

        // Assert
        Assert.EndsWith(EnvelopeSenderDomainSuffix, message.MessageId, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Creates a message with a <c>From</c> header holding the given address.
    /// </summary>
    /// <param name="from">The address of the <c>From</c> header.</param>
    /// <returns>The message.</returns>
    private static MimeMessage CreateMessage(string from)
    {
        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(from));

        return message;
    }

    /// <summary>
    /// Creates an SMTP transaction with the given envelope sender and recipients.
    /// </summary>
    /// <param name="sender">The address of the envelope sender.</param>
    /// <param name="recipients">The addresses of the envelope recipients.</param>
    /// <returns>The SMTP transaction.</returns>
    private static IMessageTransaction CreateTransaction(string sender, params string[] recipients)
    {
        var transaction = new Mock<IMessageTransaction>();
        transaction.SetupGet(t => t.From).Returns(new Mailbox(sender));
        transaction.SetupGet(t => t.To).Returns([.. recipients.Select(IMailbox (recipient) => new Mailbox(recipient))]);

        return transaction.Object;
    }

    /// <summary>
    /// Gets the addresses of every mailbox in an address list.
    /// </summary>
    /// <param name="list">The address list.</param>
    /// <returns>The addresses.</returns>
    private static List<string> GetAddresses(InternetAddressList list) => [.. list.Mailboxes.Select(mailbox => mailbox.Address)];

    /// <summary>
    /// Gets the addresses of every mailbox in the <c>To</c>, <c>Cc</c>, and <c>Bcc</c> headers of a message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The addresses.</returns>
    private static List<string> GetRecipients(MimeMessage message) => [.. GetAddresses(message.To), .. GetAddresses(message.Cc), .. GetAddresses(message.Bcc)];
}