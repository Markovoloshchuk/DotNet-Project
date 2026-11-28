namespace Platform.ServiceDefaults.Observability;

public static class TelemetryNames
{
    public const string GrpcActivitySource =
        "Clinic.Grpc";

    public const string CatalogCacheMeter =
        "Clinic.Catalog.Cache";

    public const string AppointmentsMeter =
        "Appointments.Api";

    public const string CatalogMeter =
        "Catalog.Api";

    public const string PollyMeter =
        "Polly";
}