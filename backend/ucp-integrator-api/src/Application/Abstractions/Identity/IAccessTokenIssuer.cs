namespace UcpIntegrator.Application.Abstractions.Identity;

public interface IAccessTokenIssuer
{
    IssuedToken Issue(AdminAccount account);
}
