using System;

namespace Discovery.Domain;

public class DiscoveryDomainException : Exception
{
    public string ErrorCode { get; }

    public DiscoveryDomainException(string errorCode, string message) : base(message)
    {
        ErrorCode = errorCode;
    }
}

public sealed class DimensionMismatchException : DiscoveryDomainException
{
    public DimensionMismatchException(string message) : base("dimension_mismatch", message) { }
}

public sealed class ModelOutOfDomainException : DiscoveryDomainException
{
    public ModelOutOfDomainException(string message) : base("ModelOutOfDomain", message) { }
}

public sealed class InstrumentOutOfRangeException : DiscoveryDomainException
{
    public InstrumentOutOfRangeException(string message) : base("instrument_out_of_range", message) { }
}

public sealed class HistoricalAccessDeniedException : DiscoveryDomainException
{
    public HistoricalAccessDeniedException(string message) : base("historical_unavailable", message) { }
}

public sealed class PrematurePredictionException : DiscoveryDomainException
{
    public PrematurePredictionException(string message) : base("already_seen_test_data", message) { }
}

public sealed class SchemaValidationException : DiscoveryDomainException
{
    public SchemaValidationException(string message) : base("schema_validation_failed", message) { }
}

public sealed class BudgetExceededException : DiscoveryDomainException
{
    public BudgetExceededException(string message) : base("out_of_budget", message) { }
}
