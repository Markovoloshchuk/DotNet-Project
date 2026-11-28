
namespace Platform.Aggregator.Exceptions;

public sealed class CatalogDependencyException : Exception
{
    public CatalogDependencyException(
        string message,
        Exception innerException)
        : base(message, innerException)
    {
    }
}
