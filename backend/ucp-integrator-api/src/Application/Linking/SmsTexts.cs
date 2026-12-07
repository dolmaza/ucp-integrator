using System.Globalization;

namespace UcpIntegrator.Application.Linking;

/// <summary>What the shopper is texted, in their language (en, ka). Kept short: Georgian text is sent as Unicode, 70 characters a part.</summary>
public static class SmsTexts
{
    /// <summary>The longest agent name a text carries; a longer one is cut, so a name cannot multiply the parts a text costs.</summary>
    public const int MaxAgentNameLength = 30;

    /// <summary>The code comes first, so it shows in a notification; the agent is named, so the shopper sees what the code is for.</summary>
    public static string Otp(string locale, string storeName, string agentName, string code, int minutes)
    {
        var agent = agentName.Trim();
        agent = agent.Length > MaxAgentNameLength ? agent[..MaxAgentNameLength].TrimEnd() + "…" : agent;
        if (agent.Length == 0)
        {
            return IsGeorgian(locale)
                ? $"{storeName}: თქვენი კოდია {code}. მოქმედებს {minutes} წთ. არავის გაუზიაროთ."
                : $"{storeName}: your code is {code}. Valid {minutes} min. Do not share it.";
        }

        return IsGeorgian(locale)
            ? $"{storeName}: {code} არის კოდი, რომლითაც {agent} თქვენს ანგარიშს მიებმება. მოქმედებს {minutes} წთ. არავის გაუზიაროთ."
            : $"{storeName}: {code} is your code to link {agent} to your account. Valid {minutes} min. Do not share it.";
    }

    public static string SavedCardCharged(string locale, string storeName, string amount, string orderRef) => IsGeorgian(locale)
        ? $"{storeName}: შენახული ბარათიდან ჩამოიჭრა {amount}, შეკვეთა {orderRef}."
        : $"{storeName}: your saved card was charged {amount} for order {orderRef}.";

    public static string Test(string locale, string storeName) => IsGeorgian(locale)
        ? $"{storeName}: სატესტო შეტყობინება UCP Integrator-დან."
        : $"{storeName}: test message from UCP Integrator.";

    public static string Amount(long amountMinor, string currency) =>
        (amountMinor / 100m).ToString("0.00", CultureInfo.InvariantCulture) + " " + currency;

    private static bool IsGeorgian(string locale) => locale.StartsWith("ka", StringComparison.OrdinalIgnoreCase);
}
