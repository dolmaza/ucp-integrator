namespace UcpIntegrator.Application.Linking;

public static class EmailAddresses
{
    /// <summary>The address with most of its local part hidden: <c>n•••@example.ge</c>. Enough for its owner to recognise.</summary>
    public static string Mask(string email)
    {
        var at = email.LastIndexOf('@');
        return at <= 0 ? "•••" : $"{email[0]}•••{email[at..]}";
    }
}
