namespace Naxos.Application.Common;

/// <summary>Base type for expected, client-facing failures. Mapped to <c>ProblemDetails</c> by the API.</summary>
public abstract class AppException(string message) : Exception(message);

/// <summary>The requested resource does not exist (404).</summary>
public sealed class NotFoundException(string message) : AppException(message);

/// <summary>The caller is authenticated but not allowed to perform the action (403).</summary>
public sealed class ForbiddenException(string message) : AppException(message);

/// <summary>The request conflicts with the current state, e.g. an overlapping appointment (409).</summary>
public sealed class ConflictException(string message) : AppException(message);

/// <summary>The request is malformed from a domain point of view, e.g. booking in the past (400).</summary>
public sealed class BadRequestException(string message) : AppException(message);

/// <summary>The request is well-formed but violates a business rule, e.g. outside availability (422).</summary>
public sealed class BusinessRuleException(string message) : AppException(message);

/// <summary>Credentials are missing or invalid (401).</summary>
public sealed class UnauthorizedAppException(string message) : AppException(message);
