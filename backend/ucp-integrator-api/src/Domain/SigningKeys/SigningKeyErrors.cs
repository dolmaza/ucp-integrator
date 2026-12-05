using UcpIntegrator.BuildingBlocks.Results;

namespace UcpIntegrator.Domain.SigningKeys;

public static class SigningKeyErrors
{
    public static readonly Error NotFound = Error.NotFound("SigningKey.NotFound", "There is no signing key with this id.");

    public static readonly Error ActiveCannotBeRevoked = Error.Conflict(
        "SigningKey.ActiveCannotBeRevoked", "The active key signs every response. Rotate to a new key first, then revoke this one.");

    public static readonly Error NotActive = Error.Conflict("SigningKey.NotActive", "Only the active key can be retired by a rotation.");

    public static readonly Error ChangedConcurrently = Error.Conflict(
        "SigningKey.ChangedConcurrently", "The signing keys changed while this request was handled. Reload and try again.");
}
