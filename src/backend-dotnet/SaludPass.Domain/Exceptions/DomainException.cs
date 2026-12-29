namespace SaludPass.Domain.Exceptions;

public class DomainException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }

    public DomainException(string message, string errorCode, int statusCode) : base(message)
    {
        ErrorCode = errorCode;
        StatusCode = statusCode;
    }
}

public class UnauthorizedDomainException : DomainException
{
    public UnauthorizedDomainException(string message, string errorCode = "UNAUTHORIZED")
        : base(message, errorCode, 401) { }
}

public class ForbiddenDomainException : DomainException
{
    public ForbiddenDomainException(string message, string errorCode = "FORBIDDEN")
        : base(message, errorCode, 403) { }
}

public class ConflictDomainException : DomainException
{
    public ConflictDomainException(string message, string errorCode = "CONFLICT")
        : base(message, errorCode, 409) { }
}

public class ValidationDomainException : DomainException
{
    public ValidationDomainException(string message, string errorCode = "VALIDATION_ERROR")
        : base(message, errorCode, 400) { }
}

public class NotFoundDomainException : DomainException
{
    public NotFoundDomainException(string message, string errorCode = "NOT_FOUND")
        : base(message, errorCode, 404) { }
}
