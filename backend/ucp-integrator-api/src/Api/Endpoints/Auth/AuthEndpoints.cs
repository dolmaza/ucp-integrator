using UcpIntegrator.Api.Authorization;
using UcpIntegrator.Api.Endpoints.Auth.Contracts;
using UcpIntegrator.Api.Extensions;
using UcpIntegrator.Application.Abstractions.Messaging;
using UcpIntegrator.Application.Auth.Commands.ChangePassword;
using UcpIntegrator.Application.Auth.Commands.Login;
using UcpIntegrator.Application.Auth.Commands.Logout;
using UcpIntegrator.Application.Auth.Commands.RefreshSession;
using UcpIntegrator.Application.Auth.Dtos;
using UcpIntegrator.Application.Auth.Queries.GetCurrentUser;
using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Api.Endpoints.Auth;

internal sealed class AuthEndpoints : IEndpointGroup
{
    public const string RoutePrefix = "/admin/auth";

    public void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(RoutePrefix).WithTags("Admin auth").RequireRateLimiting(RateLimitPolicies.Auth);

        // Anonymous: these are how a session starts, continues and ends; the refresh cookie is the credential.
        group.MapPost("/login", async (
                LoginRequest request,
                ICommandHandler<LoginCommand, AuthSessionDto> handler,
                HttpResponse response,
                CancellationToken ct) =>
            StartSession(await handler.HandleAsync(new LoginCommand(request.Email, request.Password), ct), response))
            .AllowAnonymous()
            .WithName("Login")
            .WithSummary("Sign in with email and password; sets the refresh cookie.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/refresh", async (
                HttpRequest request,
                ICommandHandler<RefreshSessionCommand, AuthSessionDto> handler,
                HttpResponse response,
                CancellationToken ct) =>
            StartSession(
                await handler.HandleAsync(new RefreshSessionCommand(RefreshTokenCookie.Read(request) ?? string.Empty), ct),
                response))
            .AllowAnonymous()
            .WithName("RefreshSession")
            .WithSummary("Rotate the refresh cookie and issue a new access token.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/logout", async (
                HttpRequest request,
                ICommandHandler<LogoutCommand> handler,
                HttpResponse response,
                CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(new LogoutCommand(RefreshTokenCookie.Read(request)), ct);
                RefreshTokenCookie.Clear(response);
                return result.ToHttpResult();
            })
            .AllowAnonymous()
            .WithName("Logout")
            .WithSummary("Revoke the session behind the refresh cookie and clear it.")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/change-password", async (
                ChangePasswordRequest request,
                ICommandHandler<ChangePasswordCommand, AuthSessionDto> handler,
                HttpResponse response,
                CancellationToken ct) =>
            StartSession(
                await handler.HandleAsync(new ChangePasswordCommand(request.CurrentPassword, request.NewPassword), ct),
                response))
            .RequireAuthorization(AuthorizationPolicies.AllowPendingPasswordChange)
            .WithName("ChangePassword")
            .WithSummary("Change the signed-in admin's password; ends all other sessions.")
            .Produces<AuthSessionResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/me", async (IQueryHandler<GetCurrentUserQuery, AdminProfileDto> handler, CancellationToken ct) =>
                (await handler.HandleAsync(new GetCurrentUserQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.AllowPendingPasswordChange)
            .WithName("GetCurrentAdmin")
            .WithSummary("The signed-in admin's profile.")
            .Produces<AdminProfileDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static IResult StartSession(Result<AuthSessionDto> result, HttpResponse response)
    {
        if (result.IsFailure)
        {
            if (result.Error.Type == ErrorType.Unauthorized)
            {
                RefreshTokenCookie.Clear(response);
            }

            return ResultHttpExtensions.ToProblem(result.Error);
        }

        RefreshTokenCookie.Write(response, result.Value.RefreshToken);
        return TypedResults.Ok(AuthSessionResponse.From(result.Value));
    }
}
