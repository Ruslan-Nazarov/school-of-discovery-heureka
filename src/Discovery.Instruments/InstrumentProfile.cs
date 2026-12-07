using Discovery.Domain.Models;

namespace Discovery.Instruments;

public sealed record InstrumentProfile(
    string Id,
    string NameRu,
    string NameEn,
    int EarliestEraYear,
    string MeasuredQuantityName,
    string SiUnit,
    string DefaultDisplayUnit,
    double MinRangeSi,
    double MaxRangeSi,
    double QuantizationStepSi,
    double AdditiveOffsetSi,
    double GainError,
    double DriftPerSecondSi,
    double SigmaRandomSi,
    double SequentialCorrelation,
    string CalibrationMethodRu,
    double CostPerUse,
    bool IsModernMetrologyOnly,
    string NotesRu,
    BiasModelKind BiasKind = BiasModelKind.Additive);
