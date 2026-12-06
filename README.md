# Graph SMTP Relay

An SMTP relay that sends email through Exchange Online using the Microsoft Graph API.

## Overview

The relay integrates with the Azure ecosystem for credential management and monitoring.
It forwards the MIME message to the Microsoft Graph [`sendMail`](https://learn.microsoft.com/graph/api/user-sendmail) API with the changes described below.
This preserves message details that other solutions can lose when converting MIME to JSON.

The relay is synchronous and stores nothing.
The relay waits for Microsoft Graph to accept a message before confirming acceptance to the SMTP client.
If Graph fails, the SMTP client receives a reply that tells it whether to retry:

| Condition                                           | SMTP reply  |
| --------------------------------------------------- | ----------- |
| Graph accepted the message                          | `250`       |
| Graph authentication failed (HTTP 401)              | `451 4.7.0` |
| Graph throttled the request (HTTP 429)              | `451 4.3.2` |
| Graph server error (HTTP 5xx) or unexpected failure | `451 4.3.0` |
| Connection to Graph failed or timed out             | `451 4.4.1` |
| Sender not permitted (HTTP 403)                     | `550 5.7.1` |
| Sender mailbox not found (HTTP 404)                 | `550 5.1.8` |
| Invalid recipient address                           | `550 5.1.1` |
| Message too large (HTTP 413)                        | `552 5.3.4` |
| Invalid MIME message                                | `554 5.6.0` |
| Null reverse-path (`MAIL FROM:<>`)                  | `553 5.1.7` |
| Any other rejection                                 | `554 5.0.0` |

The relay also has these limits:

- The relay limits message size to 4 MiB, the limit for a MIME message sent through Microsoft Graph.
- The relay rejects messages with a null reverse-path, such as bounces and other notifications, because Graph must send as a mailbox.

## Message rewriting

Microsoft Graph does not accept an SMTP envelope.
It uses the mailbox named in the request URL as the sender and delivers to the recipients listed in the message headers.
If the headers differ from the envelope, Graph could deliver the message differently from what the SMTP client requested.
This can happen with blind copies, mailing list distribution, forwarded messages, and spoofed `From` headers.
For example, Graph could deliver to recipients the client never addressed, skip envelope recipients missing from the headers, or display a sender that differs from the sending mailbox.

To prevent this, the relay uses the envelope to determine the sender and recipients and rewrites the headers as follows:

- The relay replaces the `From` header with the envelope sender.
- It removes any `Sender` header that does not match the envelope sender.
- It checks the `To`, `Cc`, and `Bcc` headers against the envelope and removes any addresses missing from the envelope. It also removes duplicates and flattens groups.
- It adds envelope recipients missing from those headers to `Bcc`.

The relay leaves headers that already match the envelope unchanged.

If a message has no `Message-ID` header, the relay adds one using the envelope sender's domain.
Some clients, such as PowerShell's `Send-MailMessage`, do not add one, and Graph does not return the ID that Exchange Online would otherwise assign.
This ID lets you match the relay's log entries to the message in Exchange message trace.

The relay leaves the rest of the message unchanged.
If you need more rewriting, queuing, or retries, place a [Postfix](https://www.postfix.org/) gateway in front of it.

## Authentication

The relay authenticates to Azure with a single [`DefaultAzureCredential`](https://learn.microsoft.com/dotnet/azure/sdk/authentication/credential-chains#defaultazurecredential-overview).
It uses that credential for:

- Microsoft Graph.
- Azure App Configuration and the Key Vault references it resolves (when enabled).
- Azure Monitor ingestion (when enabled).

Grant the identity these Azure roles for the optional services you use:

| Service                    | Role                                                                 |
| -------------------------- | -------------------------------------------------------------------- |
| Azure App Configuration    | `App Configuration Data Reader` on the store.                        |
| Azure Key Vault references | `Key Vault Secrets User` on each referenced vault.                   |
| Azure Monitor              | `Monitoring Metrics Publisher` on the Application Insights resource. |

See [Exchange Online authorization](#exchange-online-authorization) for the Microsoft Graph permission requirements.

### Choosing a credential with AZURE_TOKEN_CREDENTIALS

By default, `DefaultAzureCredential` tries a chain of credentials in order until one succeeds.
Set `AZURE_TOKEN_CREDENTIALS` to choose a specific credential, as shown in the [container deployment examples](#container-deployment).
See the linked credential documentation for configuration options.

## Exchange Online authorization

The relay uses application authentication, with no signed-in user.
The application identity needs permission to send as the sender's mailbox.
The relay sends each message with `POST /users/{sender}/sendMail`, where `{sender}` is the envelope sender.
After [rewriting](#message-rewriting), that is also the `From` address.
Grant the identity permission to send as every mailbox the relay will use as a sender.
Graph rejects messages if the identity lacks that permission.

Use [Exchange Online RBAC for Applications](https://learn.microsoft.com/exchange/permissions-exo/application-rbac) to grant the `Application Mail.Send` role for the mailboxes the relay should send as.
Keep the role assignment restricted to those mailboxes.

> [!WARNING]
> Do not also grant the Microsoft Graph `Mail.Send` application permission with admin consent in Entra ID.
> That grant covers every mailbox in the tenant.
> Entra ID and RBAC grants are cumulative.

## Container deployment

The container runs as a non-root user and cannot bind to ports below 1024.
The relay listens on port 2525 by default, and the examples map host port 25 to that port.
For other endpoints, choose container ports of 1024 or higher and map the host ports to them, for example `-p 587:2587`.

To run in Azure with a user-assigned managed identity:

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -e AZURE_TOKEN_CREDENTIALS=ManagedIdentityCredential \
  -e AZURE_CLIENT_ID=00000000-0000-0000-0000-000000000000 \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

To run outside Azure with an app registration and a certificate:

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -e AZURE_TOKEN_CREDENTIALS=EnvironmentCredential \
  -e AZURE_TENANT_ID=00000000-0000-0000-0000-000000000000 \
  -e AZURE_CLIENT_ID=00000000-0000-0000-0000-000000000000 \
  -e AZURE_CLIENT_CERTIFICATE_PATH=/run/secrets/client.pem \
  -v ./client.pem:/run/secrets/client.pem:ro,Z \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

Use your container host's secret management features to pass secrets to the container.

### Overriding the settings file with a bind mount

The container image stores the application, including `appsettings.json`, in `/app`.
To replace the built-in settings file, mount your own file at the same path:

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -v ./appsettings.json:/app/appsettings.json:ro,Z \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

To override specific values and keep the remaining defaults, mount the file as `/app/appsettings.Production.json` instead (or use the filename for the environment set by `DOTNET_ENVIRONMENT`).
The container runs as a non-root user, so mounted files must be readable by that user.
Mount certificate and password files the same way, and reference them with `CertificatePath` and `CertificatePasswordPath`:

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -v ./appsettings.Production.json:/app/appsettings.Production.json:ro,Z \
  -v ./smtp.pfx:/run/secrets/smtp.pfx:ro,Z \
  -v ./smtp.pfx.password:/run/secrets/smtp.pfx.password:ro,Z \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

## Logging

By default, the relay writes logs to the console as JSON, one object per line.
Each log entry includes a UTC timestamp and scopes, so container log collectors can process it:

```json
{
  "Timestamp": "2026-12-06T12:00:00.000Z",
  "EventId": 1102,
  "LogLevel": "Information",
  "Category": "GraphSmtpRelay.Services.Worker.IncomingMessageStore",
  "Message": "Microsoft Graph accepted message <id@example.com> from sender@example.com.",
  "State": {
    "Message": "Microsoft Graph accepted message <id@example.com> from sender@example.com.",
    "MessageId": "<id@example.com>",
    "Sender": "sender@example.com",
    "{OriginalFormat}": "Microsoft Graph accepted message {MessageId} from {Sender}."
  },
  "Scopes": []
}
```

Configure console output through the standard [`Logging`](https://learn.microsoft.com/dotnet/core/extensions/console-log-formatter) configuration section:

- Change `Logging:Console:FormatterName` to `simple` or `systemd` for a different format. The `Development` environment uses the `simple` formatter.
- Adjust levels with `Logging:LogLevel`.

The underlying SMTP server does not provide telemetry for every operation.

### Azure Monitor

Set `AzureMonitor:Enabled` to `true` and `AzureMonitor:ConnectionString` to the Application Insights connection string to send telemetry to Azure Monitor.
OpenTelemetry exports logs, traces, and metrics with the service name and version.
The relay authenticates with the same [credential](#authentication).
Console logging continues alongside Azure Monitor.
Use the log levels in the `Logging` section to control console output.

## Configuration

The relay reads settings from these sources in order.
Each source overrides values from earlier sources:

1. `appsettings.json`.
2. `appsettings.{Environment}.json`, where the environment comes from `DOTNET_ENVIRONMENT` and defaults to `Production`.
3. Environment variables, using `__` as the section separator, for example `Smtp__ServerName=relay.example.com` or `Smtp__Endpoints__0__Port=2526`.
4. Command-line arguments.
5. Azure App Configuration, when enabled.

The following settings show the default values:

```json
{
  "AzureAppConfiguration": {
    "Enabled": false,
    "Endpoint": null
  },
  "AzureMonitor": {
    "Enabled": false,
    "ConnectionString": null
  },
  "Graph": {
    "Scopes": ["https://graph.microsoft.com/.default"]
  },
  "Smtp": {
    "CommandWaitTimeout": "00:05:00",
    "MaxRetryCount": 5,
    "NetworkBufferSize": 128,
    "ServerName": "localhost",
    "Endpoints": [
      {
        "Address": "0.0.0.0",
        "Port": 2525,
        "Certificate": null,
        "CertificatePassword": null,
        "CertificatePasswordPath": null,
        "CertificatePath": null,
        "IsSecure": false,
        "SessionTimeout": "00:02:00",
        "SupportedSslProtocols": "None"
      }
    ]
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.Hosting.Lifetime": "Information"
    },
    "Console": {
      "FormatterName": "json",
      "FormatterOptions": {
        "IncludeScopes": true,
        "TimestampFormat": "yyyy-MM-ddTHH:mm:ss.fffZ",
        "UseUtcTimestamp": true,
        "JsonWriterOptions": {
          "Indented": false
        }
      }
    }
  }
}
```

| Option                                     | Description                                                                                                                                                                   |
| ------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `AzureAppConfiguration:Enabled`            | Adds Azure App Configuration as a configuration source.                                                                                                                       |
| `AzureAppConfiguration:Endpoint`           | The endpoint of the store, for example `https://<store>.azconfig.io`.                                                                                                         |
| `AzureMonitor:Enabled`                     | Adds the Azure Monitor exporter for logs, traces and metrics.                                                                                                                 |
| `AzureMonitor:ConnectionString`            | The Application Insights connection string.                                                                                                                                   |
| `Graph:Scopes`                             | The scopes requested for Microsoft Graph tokens. Defaults to `https://graph.microsoft.com/.default` when empty.                                                               |
| `Smtp:CommandWaitTimeout`                  | How long to wait for a client command before closing the session. At least one second.                                                                                        |
| `Smtp:MaxRetryCount`                       | The retry limit for a failed client command. At least 1.                                                                                                                      |
| `Smtp:NetworkBufferSize`                   | The network buffer size in bytes. At least 1.                                                                                                                                 |
| `Smtp:ServerName`                          | The name the server announces to clients. Required.                                                                                                                           |
| `Smtp:Endpoints`                           | The endpoints to listen on. Specify at least one.                                                                                                                             |
| `Smtp:Endpoints:N:Address`                 | The IPv4 or IPv6 address to listen on. Required.                                                                                                                              |
| `Smtp:Endpoints:N:Port`                    | The TCP port to listen on, from 1 to 65535.                                                                                                                                   |
| `Smtp:Endpoints:N:Certificate`             | The server certificate and private key as a base64-encoded PKCS#12 without a password. Do not combine with `CertificatePath` or either password option.                       |
| `Smtp:Endpoints:N:CertificatePath`         | The path to a PKCS#12 file that holds the server certificate and private key. Do not combine with `Certificate`.                                                              |
| `Smtp:Endpoints:N:CertificatePassword`     | The password of the `CertificatePath` file. Do not combine with `CertificatePasswordPath` or `Certificate`.                                                                   |
| `Smtp:Endpoints:N:CertificatePasswordPath` | The path to a file that holds the password of the `CertificatePath` file. Do not combine with `CertificatePassword` or `Certificate`. The relay ignores trailing line breaks. |
| `Smtp:Endpoints:N:IsSecure`                | Uses implicit TLS instead of offering STARTTLS. Requires a certificate.                                                                                                       |
| `Smtp:Endpoints:N:SessionTimeout`          | How long a session can stay idle before the relay closes it. At least one second.                                                                                             |
| `Smtp:Endpoints:N:SupportedSslProtocols`   | The TLS protocols the endpoint supports. Defaults to `None`, which lets the operating system choose; restrict it with, for example, `Tls12, Tls13`.                           |

An endpoint with a certificate offers STARTTLS or uses implicit TLS when `IsSecure` is `true`.
The certificate must contain a private key and be within its validity period, or the relay will not start.
The relay logs a warning when a certificate expires within 30 days.
At startup, the relay checks all options for invalid values, conflicts, and missing settings.
It will not start if any checks fail.
The relay loads certificates at startup.
If a certificate fails to load, the relay logs the full exception and exits with a nonzero code.

### Azure App Configuration

You can store the settings above in Azure App Configuration.
The relay needs the store's location before it can load settings from the store.
Set it with environment variables:

```bash
-e AzureAppConfiguration__Enabled=true \
-e AzureAppConfiguration__Endpoint=https://<store>.azconfig.io
```

The relay first loads keys with no label.
It then loads keys labeled with the environment name (`Production` by default), which override the unlabeled ones.
The relay resolves [Key Vault references](https://learn.microsoft.com/azure/azure-app-configuration/use-key-vault-references-dotnet-core) with the same [credential](#authentication).
This lets `Smtp:Endpoints:N:Certificate` point at a Key Vault certificate, which Key Vault returns as a base64-encoded PKCS#12 without a password.
