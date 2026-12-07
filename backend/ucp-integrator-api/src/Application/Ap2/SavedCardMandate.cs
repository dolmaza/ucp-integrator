using System.Text.Json.Nodes;

namespace UcpIntegrator.Application.Ap2;

/// <summary>
/// What a checkout mandate must also be before it charges a saved card with no buyer present (ADR-0013, trust model).
/// The card is charged on the word of the agent platform alone, so the mandate has to say, in the buyer's terms,
/// where the agent may buy, what, and until when. A mandate that leaves any of that open is not enough here, though
/// it is a valid AP2 mandate and pays the other ways.
/// </summary>
public static class SavedCardMandate
{
    /// <summary>How far ahead an open mandate may reach: a standing order for about a month, not an open-ended one.</summary>
    public static readonly TimeSpan MaxOpenLifetime = TimeSpan.FromDays(31);

    /// <summary>The agent closes a mandate when it buys; a closed mandate that lives longer than a day is a stored one.</summary>
    public static readonly TimeSpan MaxClosedLifetime = TimeSpan.FromDays(1);

    private static readonly string[] RequiredConstraints = [MandateConstraints.AllowedMerchants, MandateConstraints.LineItems];

    /// <returns>Null when <paramref name="mandate"/> may charge a saved card.</returns>
    public static Ap2Failure? Check(VerifiedCheckoutMandate mandate, DateTimeOffset now)
    {
        if (!mandate.IsAutonomous)
        {
            return Ap2Failure.ScopeMismatch("A saved card pays only under an open mandate the buyer approved in advance.");
        }

        foreach (var open in mandate.OpenMandates)
        {
            if (Expiry(open, now, MaxOpenLifetime, "open") is { } expiry)
            {
                return expiry;
            }

            var types = (open["constraints"] as JsonArray ?? []).OfType<JsonObject>().Select(c => CompactJws.Text(c, "type")).ToList();
            if (RequiredConstraints.Except(types, StringComparer.Ordinal).Any())
            {
                return Ap2Failure.ScopeMismatch(
                    $"A saved card pays only under an open mandate that names the merchants (`{MandateConstraints.AllowedMerchants}`) and the items (`{MandateConstraints.LineItems}`) the buyer allowed.");
            }
        }

        return Expiry(mandate.Closed, now, MaxClosedLifetime, "closed");
    }

    private static Ap2Failure? Expiry(JsonObject claims, DateTimeOffset now, TimeSpan longest, string kind)
    {
        // Measured from now, not from `iat`: what matters is how long the mandate can still be used.
        if (!CompactJws.TryInteger(claims["exp"], out var seconds))
        {
            return Ap2Failure.ScopeMismatch($"A saved card pays only under mandates that expire: the {kind} mandate carries no `exp`.");
        }

        return seconds - now.ToUnixTimeSeconds() > longest.TotalSeconds
            ? Ap2Failure.ScopeMismatch(
                $"A saved card pays only under a {kind} mandate that expires within {(longest.TotalDays >= 2 ? $"{longest.TotalDays:0} days" : $"{longest.TotalHours:0} hours")}.")
            : null;
    }
}
