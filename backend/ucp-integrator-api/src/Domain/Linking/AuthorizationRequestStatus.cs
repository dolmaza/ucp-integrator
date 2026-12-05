namespace UcpIntegrator.Domain.Linking;

public enum AuthorizationRequestStatus
{
    /// <summary>The shopper has yet to give the phone their store account uses.</summary>
    AwaitingPhone,

    /// <summary>A code was texted; the shopper has yet to enter it.</summary>
    AwaitingCode,

    /// <summary>The phone is proven and names a store customer; the shopper has yet to allow or deny the agent.</summary>
    AwaitingConsent,

    /// <summary>The shopper allowed it: an authorization code was handed to the agent, not yet exchanged.</summary>
    Approved,

    /// <summary>The agent exchanged the code for tokens.</summary>
    Completed,

    Denied,

    /// <summary>Too many wrong codes, or an exchange that went wrong; the sign-in cannot continue.</summary>
    Failed,
}
