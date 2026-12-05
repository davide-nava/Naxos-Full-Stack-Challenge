using FluentValidation;
using MediatR;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;
using Naxos.Domain.Enums;

namespace Naxos.Application.Features.Auth;

/// <summary>Public view of a user.</summary>
public sealed record UserDto(Guid Id, string Email, string FullName, UserRole Role);

/// <summary>Registers an account and signs in.</summary>
public sealed record RegisterCommand(string Email, string Password, string FullName, UserRole Role) : IRequest<UserDto>;

/// <summary>Signs in with email/password.</summary>
public sealed record LoginCommand(string Email, string Password) : IRequest<UserDto>;

/// <summary>Signs out.</summary>
public sealed record LogoutCommand : IRequest;

/// <summary>Returns the authenticated user.</summary>
public sealed record GetCurrentUserQuery : IRequest<UserDto>;

internal sealed class RegisterValidator : AbstractValidator<RegisterCommand>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain an uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain a lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain a digit.");
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Role).IsInEnum();
    }
}

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}

internal sealed class RegisterHandler(IAuthService auth) : IRequestHandler<RegisterCommand, UserDto>
{
    public async Task<UserDto> Handle(RegisterCommand request, CancellationToken ct)
    {
        var r = await auth.RegisterAsync(request.Email.Trim(), request.Password, request.FullName.Trim(), request.Role, ct);
        return new UserDto(r.UserId, r.Email, r.FullName, r.Role);
    }
}

internal sealed class LoginHandler(IAuthService auth) : IRequestHandler<LoginCommand, UserDto>
{
    public async Task<UserDto> Handle(LoginCommand request, CancellationToken ct)
    {
        var r = await auth.LoginAsync(request.Email.Trim(), request.Password, ct);
        return new UserDto(r.UserId, r.Email, r.FullName, r.Role);
    }
}

internal sealed class LogoutHandler(IAuthService auth) : IRequestHandler<LogoutCommand>
{
    public Task Handle(LogoutCommand request, CancellationToken ct) => auth.LogoutAsync();
}

internal sealed class GetCurrentUserHandler(ICurrentUser current, IUserRepository users)
    : IRequestHandler<GetCurrentUserQuery, UserDto>
{
    public async Task<UserDto> Handle(GetCurrentUserQuery request, CancellationToken ct)
    {
        var id = current.RequireUserId();
        var user = await users.GetByIdAsync(id, ct) ?? throw new UnauthorizedAppException("The account no longer exists.");
        return new UserDto(user.Id, user.Email!, user.FullName, user.Role);
    }
}
