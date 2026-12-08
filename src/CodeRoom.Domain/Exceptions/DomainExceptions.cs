namespace CodeRoom.Domain.Exceptions;

// Exceptions the business logic throws to signal an expected failure.
// They carry no HTTP details; the Api layer maps each one to a status code and a ProblemDetails body.

/// <summary>Base class for all expected (non-bug) failures.</summary>
public abstract class DomainException(string message) : Exception(message);

/// <summary>The requested resource does not exist (HTTP 404).</summary>
public sealed class NotFoundException(string message) : DomainException(message)
{
    public static NotFoundException For<T>(object key) => new($"{typeof(T).Name} '{key}' was not found.");
}

/// <summary>The request conflicts with the current state, e.g. a duplicate email (HTTP 409).</summary>
public sealed class ConflictException(string message) : DomainException(message);

/// <summary>Login or session check failed: wrong credentials, expired or revoked session (HTTP 401).</summary>
public sealed class AuthenticationFailedException(string message = "Authentication failed.") : DomainException(message);

/// <summary>The user is known but not allowed to do this, e.g. a room Viewer editing (HTTP 403).</summary>
public sealed class ForbiddenException(string message = "You do not have permission to perform this action.")
    : DomainException(message);

/// <summary>Business-rule validation failed (HTTP 400), with errors per field.</summary>
public sealed class DomainValidationException : DomainException
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public DomainValidationException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = new Dictionary<string, string[]>(errors);
    }

    public DomainValidationException(string field, string error)
        : this(new Dictionary<string, string[]> { [field] = [error] })
    {
    }
}
