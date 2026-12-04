using UcpIntegrator.Application.Abstractions.Identity;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Application.Auth.Queries.GetCurrentUser;

internal sealed class GetCurrentUserQueryHandler(ICurrentUser currentUser, IIdentityService identity)
    : IQueryHandler<GetCurrentUserQuery, AdminProfileDto>
{
    public async Task<Result<AdminProfileDto>> HandleAsync(GetCurrentUserQuery query, CancellationToken cancellationToken) =>
        currentUser.Id is { } userId && await identity.FindByIdAsync(userId, cancellationToken) is { } account
            ? AdminProfileDto.From(account)
            : AuthErrors.NotAuthenticated;
}
