namespace SaludPass.Domain.Enums;

public enum PolicyStatus
{
    Active = 1,
    Suspended = 2,
    Cancelled = 3,
    Expired = 4
}

public enum RelationshipType
{
    Conyuge = 1,
    Hijo = 2,
    Padre = 3,
    Madre = 4
}

public static class PolicyEnumExtensions
{
    public static string ToCode(this PolicyStatus status) => status switch
    {
        PolicyStatus.Active => "ACTIVA",
        PolicyStatus.Suspended => "SUSPENDIDA",
        PolicyStatus.Cancelled => "CANCELADA",
        PolicyStatus.Expired => "EXPIRADA",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Estado de póliza no soportado.")
    };

    public static string ToCode(this RelationshipType relationship) => relationship switch
    {
        RelationshipType.Conyuge => "CONYUGE",
        RelationshipType.Hijo => "HIJO",
        RelationshipType.Padre => "PADRE",
        RelationshipType.Madre => "MADRE",
        _ => throw new ArgumentOutOfRangeException(nameof(relationship), relationship, "Parentesco no soportado.")
    };

    public static bool TryParseRelationship(string value, out RelationshipType result)
    {
        switch (value.Trim().ToUpperInvariant())
        {
            case "CONYUGE":
            case "CÓNYUGE":
                result = RelationshipType.Conyuge;
                return true;
            case "HIJO":
            case "HIJA":
                result = RelationshipType.Hijo;
                return true;
            case "PADRE":
                result = RelationshipType.Padre;
                return true;
            case "MADRE":
                result = RelationshipType.Madre;
                return true;
            default:
                result = default;
                return false;
        }
    }
}
