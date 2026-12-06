FROM mcr.microsoft.com/dotnet/runtime:11.0

LABEL org.opencontainers.image.title="Graph SMTP Relay" \
      org.opencontainers.image.description="SMTP relay for sending emails with Exchange Online using the Microsoft Graph API." \
      org.opencontainers.image.licenses="MIT"

WORKDIR /app

COPY publish/ ./

USER $APP_UID

ENTRYPOINT ["dotnet", "GraphSmtpRelay.dll"]