using UcpIntegrator.Application.Linking;

namespace UcpIntegrator.Api.Linking;

/// <summary>
/// Every word of the hosted sign-in pages, in English and Georgian. Placeholders: <c>{agent}</c>, <c>{store}</c>,
/// <c>{phone}</c>, <c>{n}</c>, <c>{s}</c>; the page encodes values before putting them in.
/// </summary>
internal static class SignInTexts
{
    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        ["lang.label"] = "Language",
        ["for"] = "{agent} is asking to shop here for you.",
        ["step.phone"] = "Phone",
        ["step.code"] = "Code",
        ["step.consent"] = "Allow",
        ["steps.label"] = "Step {n} of 3",
        ["phone.title"] = "Sign in with your phone",
        ["phone.intro"] = "{agent} wants to shop at {store} for you. Enter the mobile number of your {store} account and we will text you a code.",
        ["phone.label"] = "Mobile number",
        ["phone.hint"] = "A Georgian number can be entered without +995.",
        ["phone.submit"] = "Text me a code",
        ["code.title"] = "Enter the code",
        ["code.intro"] = "We texted a {n}-digit code to {phone}.",
        ["code.label"] = "Code",
        ["code.submit"] = "Continue",
        ["code.resend"] = "Send a new code",
        ["code.wait"] = "New code in {s} s",
        ["code.change"] = "Use another number",
        ["consent.title"] = "Allow {agent} to shop for you?",
        ["consent.intro"] = "You are signed in to {store}. If you allow it, {agent} can:",
        ["consent.verified"] = "Verified",
        ["consent.checkout"] = "Fill in your name, email and phone when it checks out for you.",
        ["consent.addresses"] = "Offer your saved delivery addresses.",
        ["consent.cards"] = "Pay with a card you saved at {store}, only within the limits the store sets. You get a text after every such payment.",
        ["consent.note"] = "{agent} never sees your card number or your password. You can unlink it at any time in {agent}.",
        ["consent.allow"] = "Allow",
        ["consent.deny"] = "Don't allow",
        ["ended.title"] = "This sign-in has ended",
        ["ended.stamp"] = "Ended",
        ["ended.intro"] = "Go back to {agent} and start again.",
        ["error.title"] = "This sign-in can't continue",
        ["error.intro"] = "Go back to your assistant and start again from there.",
        ["secured"] = "Secured by UCP Integrator",
        ["privacy"] = "Privacy",
        ["terms"] = "Terms",
        ["problem.unknown_client"] = "This link does not come from an assistant the store knows.",
        ["problem.bad_redirect"] = "This sign-in link is not valid.",
        ["problem.unavailable"] = "The store can't sign you in right now. Try again in a few minutes.",
        ["problem.phone_invalid"] = "Enter a mobile number with its country code, for example +995 555 12 34 56.",
        ["problem.phone_throttled"] = "Too many codes were sent to this number. Try again in an hour.",
        ["problem.sms_failed"] = "We could not send the text. Check the number and try again.",
        ["problem.code_wrong"] = "That code is not right. Check the text and try again.",
        ["problem.code_expired"] = "That code has expired. Send a new one.",
        ["problem.too_many_attempts"] = "Too many wrong codes. Go back to {agent} and start again.",
        ["problem.too_many_codes"] = "Too many codes for this sign-in. Go back to {agent} and start again.",
        ["problem.resend_too_soon"] = "Wait a moment before asking for a new code.",
        ["problem.no_account"] = "{store} has no account with that number. Try the number you use when you shop there.",
        ["problem.ended"] = "This sign-in has ended. Go back to {agent} and start again.",
    };

    private static readonly Dictionary<string, string> Ka = new(StringComparer.Ordinal)
    {
        ["lang.label"] = "ენა",
        ["for"] = "{agent} ითხოვს, რომ აქ თქვენ მაგივრად იყიდოს.",
        ["step.phone"] = "ნომერი",
        ["step.code"] = "კოდი",
        ["step.consent"] = "ნებართვა",
        ["steps.label"] = "ნაბიჯი {n} 3-დან",
        ["phone.title"] = "შესვლა ტელეფონით",
        ["phone.intro"] = "{agent} ითხოვს, რომ თქვენ მაგივრად იყიდოს მაღაზიაში „{store}“. შეიყვანეთ ამ მაღაზიის ანგარიშის მობილურის ნომერი და კოდს SMS-ით გამოგიგზავნით.",
        ["phone.label"] = "მობილურის ნომერი",
        ["phone.hint"] = "ქართული ნომერი შეგიძლიათ +995-ის გარეშე შეიყვანოთ.",
        ["phone.submit"] = "კოდის გამოგზავნა",
        ["code.title"] = "შეიყვანეთ კოდი",
        ["code.intro"] = "{n}-ნიშნა კოდი გამოვგზავნეთ ნომერზე {phone}.",
        ["code.label"] = "კოდი",
        ["code.submit"] = "გაგრძელება",
        ["code.resend"] = "ახალი კოდის გამოგზავნა",
        ["code.wait"] = "ახალი კოდი {s} წამში",
        ["code.change"] = "სხვა ნომრის გამოყენება",
        ["consent.title"] = "ნებას რთავთ, რომ {agent} თქვენ მაგივრად იყიდოს?",
        ["consent.intro"] = "მაღაზიაში „{store}“ შესული ხართ. თუ ნებას დართავთ, {agent} შეძლებს:",
        ["consent.verified"] = "დადასტურდა",
        ["consent.checkout"] = "შეკვეთისას თქვენი სახელის, ელფოსტისა და ტელეფონის შევსებას.",
        ["consent.addresses"] = "თქვენი შენახული მიწოდების მისამართების შეთავაზებას.",
        ["consent.cards"] = "მაღაზიაში „{store}“ შენახული ბარათით გადახდას, მხოლოდ მაღაზიის დადგენილ ლიმიტებში. ყოველი ასეთი გადახდის შემდეგ SMS-ს მიიღებთ.",
        ["consent.note"] = "{agent} ვერასდროს ხედავს თქვენი ბარათის ნომერს ან პაროლს. კავშირის გაუქმება ნებისმიერ დროს შეგიძლიათ თავად {agent}-დან.",
        ["consent.allow"] = "ნების დართვა",
        ["consent.deny"] = "უარი",
        ["ended.title"] = "შესვლა დასრულდა",
        ["ended.stamp"] = "დასრულდა",
        ["ended.intro"] = "დაბრუნდით {agent}-თან და თავიდან დაიწყეთ.",
        ["error.title"] = "შესვლის გაგრძელება ვერ ხერხდება",
        ["error.intro"] = "დაბრუნდით ასისტენტთან და იქიდან დაიწყეთ თავიდან.",
        ["secured"] = "დაცულია UCP Integrator-ით",
        ["privacy"] = "კონფიდენციალურობა",
        ["terms"] = "პირობები",
        ["problem.unknown_client"] = "ეს ბმული მაღაზიისთვის უცნობი ასისტენტისგანაა.",
        ["problem.bad_redirect"] = "შესვლის ეს ბმული არასწორია.",
        ["problem.unavailable"] = "მაღაზია ახლა ვერ შეგიყვანთ. სცადეთ რამდენიმე წუთში.",
        ["problem.phone_invalid"] = "შეიყვანეთ მობილურის ნომერი ქვეყნის კოდით, მაგალითად +995 555 12 34 56.",
        ["problem.phone_throttled"] = "ამ ნომერზე ძალიან ბევრი კოდი გაიგზავნა. სცადეთ ერთ საათში.",
        ["problem.sms_failed"] = "SMS ვერ გაიგზავნა. შეამოწმეთ ნომერი და სცადეთ თავიდან.",
        ["problem.code_wrong"] = "კოდი არასწორია. შეამოწმეთ SMS და სცადეთ თავიდან.",
        ["problem.code_expired"] = "კოდს ვადა გაუვიდა. მოითხოვეთ ახალი.",
        ["problem.too_many_attempts"] = "ძალიან ბევრი არასწორი კოდი. დაბრუნდით {agent}-თან და თავიდან დაიწყეთ.",
        ["problem.too_many_codes"] = "ამ შესვლისთვის ძალიან ბევრი კოდი გაიგზავნა. დაბრუნდით {agent}-თან და თავიდან დაიწყეთ.",
        ["problem.resend_too_soon"] = "ახალი კოდის მოთხოვნამდე ცოტა დაიცადეთ.",
        ["problem.no_account"] = "მაღაზიაში „{store}“ ამ ნომრით ანგარიში არ არის. სცადეთ ის ნომერი, რომლითაც იქ ყიდულობთ.",
        ["problem.ended"] = "შესვლა დასრულდა. დაბრუნდით {agent}-თან და თავიდან დაიწყეთ.",
    };

    public static string Get(string locale, string key) =>
        (locale == SignInLocales.Georgian ? Ka : En).TryGetValue(key, out var text) ? text : En[key];

    public static IEnumerable<string> Keys => En.Keys;

    public static bool HasGeorgian(string key) => Ka.ContainsKey(key);
}
