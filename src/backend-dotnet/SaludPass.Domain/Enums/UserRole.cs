namespace SaludPass.Domain.Enums;

/// <summary>
/// Roles corporativos base de la plataforma SaludPass.
/// </summary>
public enum UserRole
{
    Afiliado = 1,
    Analista = 2,
    Auditor = 3
}

public static class RoleNames
{
    public const string Afiliado = "AFILIADO";
    public const string Analista = "ANALISTA";
    public const string Auditor = "AUDITOR";

    public static string ToClaimValue(this UserRole role) => role switch
    {
        UserRole.Afiliado => Afiliado,
        UserRole.Analista => Analista,
        UserRole.Auditor => Auditor,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Rol no soportado.")
    };
}
