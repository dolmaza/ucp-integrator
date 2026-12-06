namespace UcpIntegrator.Application.Linking;

/// <summary>What the shopper is emailed, in their language (en, ka). Plain text.</summary>
public static class EmailTexts
{
    /// <summary>The code that confirms a first linking; it names the assistant, so a code asked for by someone else is recognised.</summary>
    public static (string Subject, string Text) LinkCode(string locale, string storeName, string agentName, string code, int minutes) => IsGeorgian(locale)
        ? ($"{storeName}: დადასტურების კოდი {code}",
            $"{agentName} ითხოვს თქვენს ანგარიშთან დაკავშირებას მაღაზიაში {storeName}.\n\n" +
            $"დადასტურების კოდი: {code}\nმოქმედებს {minutes} წუთი.\n\n" +
            "თუ ეს თქვენ არ მოგითხოვიათ, კოდი არავის გაუზიაროთ და ეს წერილი უგულებელყავით: ანგარიში არ დაკავშირდება.")
        : ($"{storeName}: your confirmation code is {code}",
            $"{agentName} is asking to be linked to your account at {storeName}.\n\n" +
            $"Confirmation code: {code}\nValid for {minutes} minutes.\n\n" +
            "If you did not ask for this, do not share the code and ignore this email: nothing will be linked.");

    public static (string Subject, string Text) Linked(string locale, string storeName, string agentName) => IsGeorgian(locale)
        ? ($"{storeName}: {agentName} დაუკავშირდა თქვენს ანგარიშს",
            $"{agentName} ახლა დაკავშირებულია თქვენს ანგარიშთან მაღაზიაში {storeName}. " +
            "მას შეუძლია თქვენი სახელით შეკვეთის გაფორმება, თქვენი შენახული მისამართებისა და ბარათების გამოყენებით.\n\n" +
            $"თუ ეს თქვენ არ გაგიკეთებიათ, დაუყოვნებლივ დაუკავშირდით მაღაზიას {storeName}, რომ კავშირი გააუქმოს.")
        : ($"{storeName}: {agentName} was linked to your account",
            $"{agentName} is now linked to your account at {storeName}. " +
            "It can check out for you, using your saved addresses and cards.\n\n" +
            $"If this was not you, contact {storeName} at once to have the link removed.");

    private static bool IsGeorgian(string locale) => locale.StartsWith("ka", StringComparison.OrdinalIgnoreCase);
}
