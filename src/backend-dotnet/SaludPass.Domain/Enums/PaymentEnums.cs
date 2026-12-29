namespace SaludPass.Domain.Enums;

public enum PaymentStatus
{
    Completed = 1,
    Failed = 2
}

public enum PaymentMethod
{
    Tarjeta = 1,
    Transferencia = 2
}

public static class PaymentEnumExtensions
{
    public static string ToCode(this PaymentStatus status) => status switch
    {
        PaymentStatus.Completed => "COMPLETADO",
        PaymentStatus.Failed => "FALLIDO",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Estado de pago no soportado.")
    };

    public static string ToCode(this PaymentMethod method) => method switch
    {
        PaymentMethod.Tarjeta => "TARJETA",
        PaymentMethod.Transferencia => "TRANSFERENCIA",
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Método de pago no soportado.")
    };

    public static bool TryParseMethod(string value, out PaymentMethod result)
    {
        switch (value.Trim().ToUpperInvariant())
        {
            case "TARJETA":
                result = PaymentMethod.Tarjeta;
                return true;
            case "TRANSFERENCIA":
                result = PaymentMethod.Transferencia;
                return true;
            default:
                result = default;
                return false;
        }
    }
}
