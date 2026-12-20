# Graph SMTP Relay

An SMTP relay that sends email through Exchange Online using Microsoft Graph.

## Relay behavior

The relay forwards MIME messages using the [Microsoft Graph `sendMail` API](https://learn.microsoft.com/graph/api/user-sendmail).
It waits for Graph to accept the message before replying `250` to the SMTP client.
The relay does not store messages and relies on the SMTP client to handle retries.
For local queuing or additional rewriting, use an upstream gateway such as [Postfix](https://www.postfix.org/).

### Message headers and limits

Graph sends the message from the mailbox specified in `POST /users/{sender}/sendMail` and determines the recipients from the MIME headers.
Before submitting the message, the relay uses the SMTP envelope sender for `{sender}` and updates the headers as needed.

- Sets `From` to the envelope sender if needed.
  Retains the `Sender` header only if it appears once and contains only the envelope sender's address.
- Keeps only envelope recipients in `To`, `Cc`, and `Bcc`.
  Flattens groups, removes duplicates, and adds any missing envelope recipients to `Bcc`.
- Generates a `Message-ID` using the envelope sender's domain if the message does not contain exactly one valid message ID.
  Logs the message ID to help locate the message using Exchange message trace.

The relay preserves the original MIME body.

- **Resent headers.**
  The relay permanently rejects messages containing any top-level header beginning with `Resent-`, such as `Resent-To`, without submitting the message to Graph.
- **Message size.**
  The relay limits incoming SMTP messages to the Microsoft Graph limit of 4 MiB.
- **Null reverse-path.**
  The relay rejects `MAIL FROM:<>` transactions, including many bounce messages, because Graph needs a sender mailbox.

### SMTP replies

A `451` reply indicates a temporary failure and allows the SMTP client to retry.
A `5xx` reply indicates a permanent failure.

| Condition                                                                            | SMTP reply  |
| ------------------------------------------------------------------------------------ | ----------- |
| Graph accepted the message                                                           | `250`       |
| Token acquisition or Graph authentication failed (HTTP 401)                          | `451 4.7.0` |
| Graph throttled the request (HTTP 429)                                               | `451 4.3.2` |
| Graph server error (HTTP 5xx) or unexpected relay failure                            | `451 4.3.0` |
| Connection to Graph failed or timed out                                              | `451 4.4.1` |
| Sender lacks permission (HTTP 403)                                                   | `550 5.7.1` |
| Sender mailbox not found (HTTP 404)                                                  | `550 5.1.8` |
| Invalid recipient address                                                            | `550 5.1.1` |
| Declared (`SIZE`) or actual message size exceeds 4 MiB                               | `552`       |
| Graph reports that the message is too large (HTTP 413 or `ErrorMessageSizeExceeded`) | `552 5.3.4` |
| Null reverse-path (`MAIL FROM:<>`)                                                   | `553 5.1.7` |
| Invalid MIME or a top-level `Resent-*` header                                        | `554 5.6.0` |
| Other Graph rejection                                                                | `554 5.0.0` |

## Identity and permissions

The relay uses a single [`DefaultAzureCredential`](https://learn.microsoft.com/dotnet/azure/sdk/authentication/credential-chains#defaultazurecredential-overview) instance to authenticate to Microsoft Graph and any enabled Azure services.
By default, `DefaultAzureCredential` attempts to authenticate using a predefined chain of credentials.
Set [`AZURE_TOKEN_CREDENTIALS`](https://learn.microsoft.com/dotnet/azure/sdk/authentication/credential-chains#use-a-specific-credential) to restrict authentication to a specific credential type.
Use `ManagedIdentityCredential` for an Azure managed identity or `EnvironmentCredential` for an app registration configured through environment variables.

The relay authenticates as an application.
Use [Exchange Online RBAC for Applications](https://learn.microsoft.com/exchange/permissions-exo/application-rbac) to assign the `Application Mail.Send` role to the relay identity and scope the assignment to the mailboxes from which the relay is authorized to send email.

> [!WARNING]
> Avoid granting the same identity the tenant-wide Microsoft Graph `Mail.Send` application permission in Entra ID.
> Use an Exchange Online RBAC scope to restrict access to the intended mailboxes.

The relay identity requires the appropriate Azure RBAC role for each enabled Azure service.

| Service                    | Role and scope                                                      |
| -------------------------- | ------------------------------------------------------------------- |
| Azure App Configuration    | `App Configuration Data Reader` on the store                        |
| Azure Key Vault references | `Key Vault Secrets User` on each referenced vault                   |
| Azure Monitor              | `Monitoring Metrics Publisher` on the Application Insights resource |

## Container deployment

The container runs as a non-root user and listens on port 2525 by default.
The following examples map host port 25 to container port 2525.
For additional endpoints, use container ports of 1024 or higher, such as `-p 587:2587`.

### Azure managed identity

Use a user-assigned managed identity and set `AZURE_CLIENT_ID` to its client ID.

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -e AZURE_TOKEN_CREDENTIALS=ManagedIdentityCredential \
  -e AZURE_CLIENT_ID=00000000-0000-0000-0000-000000000000 \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

### App registration and certificate

When running outside Azure, use the app registration's tenant ID, client ID, and client certificate.
Use the container host's secret management features to protect sensitive files.

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -e AZURE_TOKEN_CREDENTIALS=EnvironmentCredential \
  -e AZURE_TENANT_ID=00000000-0000-0000-0000-000000000000 \
  -e AZURE_CLIENT_ID=00000000-0000-0000-0000-000000000000 \
  -e AZURE_CLIENT_CERTIFICATE_PATH=/run/secrets/client.pem \
  -v ./client.pem:/run/secrets/client.pem:ro,Z \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

### Mounting configuration and certificate files

To replace the built-in configuration file, mount your own file at `/app/appsettings.json`.

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -v ./appsettings.json:/app/appsettings.json:ro,Z \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

Mount a file at `/app/appsettings.Production.json` to override only selected settings.
If `DOTNET_ENVIRONMENT` is set, use the corresponding `appsettings.{Environment}.json` filename.
Ensure the container's non-root user has read access to the mounted files.

Mount SMTP certificate and password files separately.
Set `CertificatePath` and `CertificatePasswordPath` to the corresponding paths within the container.
The example mounts these files under `/run/secrets`.

```bash
podman run -d --name graph-smtp-relay -p 25:2525 \
  -v ./appsettings.Production.json:/app/appsettings.Production.json:ro,Z \
  -v ./smtp.pfx:/run/secrets/smtp.pfx:ro,Z \
  -v ./smtp.pfx.password:/run/secrets/smtp.pfx.password:ro,Z \
  ghcr.io/jcasale/graph-smtp-relay:latest
```

## Configuration

The relay loads settings in the order listed below, with later sources taking precedence.

1. `appsettings.json`.
2. `appsettings.{Environment}.json`.
   The `DOTNET_ENVIRONMENT` variable specifies the environment, which defaults to `Production` if the variable is not set.
3. Environment variables.
   Use double underscores (`__`) to separate configuration key segments, as in `Smtp__ServerName=relay.example.com` or `Smtp__Endpoints__0__Port=2526`.
4. Command-line arguments.
5. Azure App Configuration, when enabled.

These defaults apply in the `Production` environment.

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
        "SessionTimeout": "00:30:00",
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

### Settings reference

| Option                                     | Description                                                                                                                                                 |
| ------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `AzureAppConfiguration:Enabled`            | Load settings from Azure App Configuration.                                                                                                                 |
| `AzureAppConfiguration:Endpoint`           | Azure App Configuration store URL, such as `https://<store>.azconfig.io`.                                                                                   |
| `AzureMonitor:Enabled`                     | Export logs, traces, and metrics to Azure Monitor.                                                                                                          |
| `AzureMonitor:ConnectionString`            | Application Insights connection string.                                                                                                                     |
| `Graph:Scopes`                             | Scopes used to acquire access tokens for Microsoft Graph. An empty list uses `https://graph.microsoft.com/.default`.                                        |
| `Smtp:CommandWaitTimeout`                  | Maximum time to wait for a client command before closing the session. Minimum of one second. `SessionTimeout` still applies and can end the session sooner. |
| `Smtp:MaxRetryCount`                       | Maximum number of retries for a failed client command. Minimum of 1.                                                                                        |
| `Smtp:NetworkBufferSize`                   | Network buffer size in bytes. Minimum of 1.                                                                                                                 |
| `Smtp:ServerName`                          | Server name advertised to SMTP clients. Required.                                                                                                           |
| `Smtp:Endpoints`                           | SMTP listening endpoints. At least one endpoint is required.                                                                                                |
| `Smtp:Endpoints:N:Address`                 | IPv4 or IPv6 address on which to listen. Required.                                                                                                          |
| `Smtp:Endpoints:N:Port`                    | TCP listening port. Valid values range from 1 to 65535.                                                                                                     |
| `Smtp:Endpoints:N:Certificate`             | Base64-encoded, passwordless PKCS#12 data containing a certificate and private key. Specify either `Certificate` or `CertificatePath`.                      |
| `Smtp:Endpoints:N:CertificatePath`         | Path to a PKCS#12 file containing a certificate and private key. Specify a password if the file requires one.                                               |
| `Smtp:Endpoints:N:CertificatePassword`     | Password for the PKCS#12 file specified by `CertificatePath`. Specify either this option or `CertificatePasswordPath` for a password-protected file.        |
| `Smtp:Endpoints:N:CertificatePasswordPath` | Path to a file containing the password for the PKCS#12 file. The relay trims trailing line breaks from the password.                                        |
| `Smtp:Endpoints:N:IsSecure`                | Enables implicit TLS and requires a certificate. If a certificate is configured and `IsSecure` is `false`, the endpoint offers STARTTLS.                    |
| `Smtp:Endpoints:N:SessionTimeout`          | Maximum total duration of a session, regardless of activity. Minimum of one second.                                                                         |
| `Smtp:Endpoints:N:SupportedSslProtocols`   | Specify `None` to let the operating system select the supported protocols, or explicitly specify protocols such as `Tls12, Tls13`.                          |

At startup, the relay validates its configuration and loads any configured certificates.
Each certificate must have an associated private key and be within its validity period.
The relay logs a warning for certificates that expire within the next 30 days.

Invalid configuration settings prevent the relay from starting.
If the relay fails to load a certificate, it logs the exception and exits with a nonzero exit code.

### Azure App Configuration

Add the following options to `podman run` to enable Azure App Configuration at startup.
Replace `<store>` with your store name.

```bash
-e AzureAppConfiguration__Enabled=true \
-e AzureAppConfiguration__Endpoint=https://<store>.azconfig.io
```

Settings with a label matching the current environment (`Production` by default) take precedence over unlabeled settings.
The relay uses `DefaultAzureCredential` to read the store and resolve [Key Vault references](https://learn.microsoft.com/azure/azure-app-configuration/use-key-vault-references-dotnet-core).
Assign the relay identity the `App Configuration Data Reader` role on the store and the `Key Vault Secrets User` role on each referenced vault.
You can use a Key Vault reference for `Smtp:Endpoints:N:Certificate` if the referenced secret contains base64-encoded, passwordless PKCS#12 data.

## Logging

### Console

The default console formatter writes each log entry as a single line of JSON, including a UTC timestamp and logging scopes.

```json
{
  "Timestamp": "2026-12-06T12:00:00.000Z",
  "EventId": 1102,
  "LogLevel": "Information",
  "Category": "GraphSmtpRelay.Services.Worker.IncomingMessageStore",
  "Message": "Microsoft Graph accepted message id@example.com from sender@example.com.",
  "State": {
    "Message": "Microsoft Graph accepted message id@example.com from sender@example.com.",
    "MessageId": "id@example.com",
    "Sender": "sender@example.com",
    "{OriginalFormat}": "Microsoft Graph accepted message {MessageId} from {Sender}."
  },
  "Scopes": []
}
```

Set `Logging:LogLevel` to control console log levels.
Set `Logging:Console:FormatterName` to `simple` or `systemd` to change the [console format](https://learn.microsoft.com/dotnet/core/extensions/console-log-formatter).
The `Development` environment uses `simple`.
The telemetry available for SMTP operations is limited by the underlying SMTP server.

### Azure Monitor

Set `AzureMonitor:Enabled` to `true` and `AzureMonitor:ConnectionString` to the Application Insights connection string.
Assign the relay identity the `Monitoring Metrics Publisher` role on that Application Insights resource.
The exporter uses `DefaultAzureCredential` to authenticate and includes the service name and version in the exported telemetry.
