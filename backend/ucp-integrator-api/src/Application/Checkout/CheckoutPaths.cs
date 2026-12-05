namespace UcpIntegrator.Application.Checkout;

/// <summary>JSONPaths into the checkout response that messages point at (checkout/index.md, The path Field).</summary>
internal static class CheckoutPaths
{
    public const string Status = "$.status";
    public const string LineItems = "$.line_items";
    public const string BuyerEmail = "$.buyer.email";
    public const string BuyerPhone = "$.buyer.phone_number";
    public const string BuyerFirstName = "$.buyer.first_name";
    public const string BuyerPersonalId = "$.buyer.personal_id";
    public const string Method = "$.fulfillment.methods[0]";
    public const string Destinations = Method + ".destinations";
    public const string Destination = Destinations + "[0]";
    public const string SelectedOption = Method + ".groups[0].selected_option_id";
}
