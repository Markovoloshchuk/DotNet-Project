using System.Diagnostics;

namespace Platform.ServiceDefaults.Messaging;

public static class MessagingTelemetry
{
    public const string ActivitySourceName =
        "Platform.Messaging";

    public static readonly ActivitySource ActivitySource =
        new(ActivitySourceName);
}