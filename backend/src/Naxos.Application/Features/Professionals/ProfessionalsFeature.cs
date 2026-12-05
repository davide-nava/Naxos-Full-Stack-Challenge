using MediatR;
using Naxos.Application.Abstractions;
using Naxos.Application.Common;

namespace Naxos.Application.Features.Professionals;

/// <summary>A bookable professional.</summary>
public sealed record ProfessionalDto(Guid Id, string FullName);

/// <summary>Lists professionals.</summary>
public sealed record ListProfessionalsQuery : IRequest<IReadOnlyList<ProfessionalDto>>;

internal sealed class ListProfessionalsHandler(IUserRepository users, ICurrentUser current)
    : IRequestHandler<ListProfessionalsQuery, IReadOnlyList<ProfessionalDto>>
{
    public async Task<IReadOnlyList<ProfessionalDto>> Handle(ListProfessionalsQuery request, CancellationToken ct)
    {
        current.RequireUserId();
        return (await users.ListProfessionalsAsync(ct)).Select(u => new ProfessionalDto(u.Id, u.FullName)).ToList();
    }
}
