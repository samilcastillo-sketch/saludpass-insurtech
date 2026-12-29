namespace SaludPass.Domain.Enums;

public enum ClaimType
{
    AutorizacionMedica = 1,
    Reembolso = 2
}

public enum ClaimStatus
{
    Received = 1,
    InReview = 2,
    Observed = 3,
    Approved = 4,
    Rejected = 5
}

public static class ClaimEnumExtensions
{
    public static string ToCode(this ClaimType type) => type switch
    {
        ClaimType.AutorizacionMedica => "AUTORIZACION_MEDICA",
        ClaimType.Reembolso => "REEMBOLSO",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Tipo de reclamo no soportado.")
    };

    public static string ToPrefix(this ClaimType type) => type switch
    {
        ClaimType.AutorizacionMedica => "AUT",
        ClaimType.Reembolso => "REE",
        _ => "CLM"
    };

    public static string ToCode(this ClaimStatus status) => status switch
    {
        ClaimStatus.Received => "RECIBIDO",
        ClaimStatus.InReview => "EN_REVISION",
        ClaimStatus.Observed => "OBSERVADO",
        ClaimStatus.Approved => "APROBADO",
        ClaimStatus.Rejected => "RECHAZADO",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Estado no soportado.")
    };

    public static bool TryParseType(string value, out ClaimType result)
    {
        switch (value.Trim().ToUpperInvariant())
        {
            case "AUTORIZACION_MEDICA":
            case "AUTORIZACION":
                result = ClaimType.AutorizacionMedica;
                return true;
            case "REEMBOLSO":
                result = ClaimType.Reembolso;
                return true;
            default:
                result = default;
                return false;
        }
    }

    public static bool TryParseStatus(string value, out ClaimStatus result)
    {
        switch (value.Trim().ToUpperInvariant())
        {
            case "RECIBIDO":
                result = ClaimStatus.Received;
                return true;
            case "EN_REVISION":
                result = ClaimStatus.InReview;
                return true;
            case "OBSERVADO":
                result = ClaimStatus.Observed;
                return true;
            case "APROBADO":
                result = ClaimStatus.Approved;
                return true;
            case "RECHAZADO":
                result = ClaimStatus.Rejected;
                return true;
            default:
                result = default;
                return false;
        }
    }
}

/// <summary>
/// Máquina de estados finita explícita para autorizaciones médicas y reembolsos.
/// APROBADO y RECHAZADO son estados terminales inmutables.
/// </summary>
public static class ClaimStateMachine
{
    private static readonly IReadOnlyDictionary<ClaimStatus, ClaimStatus[]> AllowedTransitions =
        new Dictionary<ClaimStatus, ClaimStatus[]>
        {
            [ClaimStatus.Received] = new[] { ClaimStatus.InReview },
            [ClaimStatus.InReview] = new[] { ClaimStatus.Observed, ClaimStatus.Approved, ClaimStatus.Rejected },
            [ClaimStatus.Observed] = new[] { ClaimStatus.InReview },
            [ClaimStatus.Approved] = Array.Empty<ClaimStatus>(),
            [ClaimStatus.Rejected] = Array.Empty<ClaimStatus>()
        };

    public static bool CanTransition(ClaimStatus from, ClaimStatus to) =>
        AllowedTransitions.TryGetValue(from, out var allowed) && allowed.Contains(to);

    public static bool CanUploadAttachments(ClaimStatus status) =>
        status is ClaimStatus.Received or ClaimStatus.Observed;
}
