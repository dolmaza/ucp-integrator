using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using UcpIntegrator.Application.Linking;
using UcpIntegrator.Domain.Linking;

namespace UcpIntegrator.Api.Linking;

/// <summary>
/// Renders the hosted sign-in pages (ADR-0015) as plain HTML: no framework and one small script, so they load fast
/// on a phone in an agent's in-app browser. Every value is HTML-encoded before it reaches the markup.
/// </summary>
internal static class SignInPage
{
    public const string AssetVersion = "2";

    // Every script the pages are written in passes through as itself; markup characters are still encoded.
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    public static string Render(SignInView view, string basePath)
    {
        var l = view.Locale;
        string T(string key) => Fill(SignInTexts.Get(l, key), view);
        var action = $"{basePath}/{view.Id}";
        var body = new StringBuilder();
        string title;

        switch (view.Step)
        {
            case SignInStep.Phone:
                title = T("phone.title");
                body.Append(Problem(view, T));
                body.Append(CultureInfo.InvariantCulture, $"""
                    <form method="post" action="{action}/phone" novalidate>
                      <div class="field">
                        <label for="phone">{T("phone.label")}</label>
                        <input id="phone" name="phone" type="tel" inputmode="tel" autocomplete="tel" placeholder="+995 5XX XX XX XX" required autofocus
                          aria-describedby="phone-hint{(IsPhoneProblem(view) ? " problem" : string.Empty)}"{(IsPhoneProblem(view) ? " aria-invalid=\"true\"" : string.Empty)}>
                        <p class="hint" id="phone-hint">{T("phone.hint")}</p>
                      </div>
                      <button type="submit" class="button primary wide submit">{T("phone.submit")}</button>
                    </form>
                    """);
                return Page(view, title, T("phone.intro"), 1, body.ToString(), basePath);

            case SignInStep.Code:
                title = T("code.title");
                var wrong = view.Problem is { } p && (p == SignInProblem.CodeWrong || p == SignInProblem.CodeExpired);
                body.Append(Problem(view, T));
                body.Append(CultureInfo.InvariantCulture, $"""
                    <form method="post" action="{action}/code" novalidate>
                      <div class="field">
                        <label for="code">{T("code.label")}</label>
                        <input id="code" name="code" class="code" type="text" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9]*"
                          maxlength="{view.CodeLength}" required autofocus{(wrong ? " aria-invalid=\"true\" aria-describedby=\"problem\"" : string.Empty)}>
                      </div>
                      <button type="submit" class="button primary wide submit">{T("code.submit")}</button>
                    </form>
                    <div class="actions">
                      <form method="post" action="{action}/resend">
                        <button class="button quiet" type="submit" data-wait="{view.ResendInSeconds}" data-ready="{Attr(T("code.resend"))}"
                          data-template="{Attr(T("code.wait"))}">{T("code.resend")}</button>
                      </form>
                      <form method="post" action="{action}/change-phone">
                        <button class="button quiet" type="submit">{T("code.change")}</button>
                      </form>
                    </div>
                    """);
                return Page(view, title, T("code.intro"), 2, body.ToString(), basePath);

            case SignInStep.Email:
                title = T("email.title");
                var wrongEmailCode = view.Problem is { } e && (e == SignInProblem.CodeWrong || e == SignInProblem.CodeExpired);
                body.Append(Problem(view, T));
                body.Append(CultureInfo.InvariantCulture, $"""
                    <form method="post" action="{action}/email-code" novalidate>
                      <div class="field">
                        <label for="code">{T("email.label")}</label>
                        <input id="code" name="code" class="code" type="text" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9]*"
                          maxlength="{view.CodeLength}" required autofocus{(wrongEmailCode ? " aria-invalid=\"true\" aria-describedby=\"problem\"" : string.Empty)}>
                      </div>
                      <button type="submit" class="button primary wide submit">{T("email.submit")}</button>
                    </form>
                    <div class="actions">
                      <form method="post" action="{action}/email-resend">
                        <button class="button quiet" type="submit" data-wait="{view.ResendInSeconds}" data-ready="{Attr(T("email.resend"))}"
                          data-template="{Attr(T("code.wait"))}">{T("email.resend")}</button>
                      </form>
                    </div>
                    """);
                return Page(view, title, T("email.intro"), 2, body.ToString(), basePath);

            case SignInStep.Consent:
                title = T("consent.title");
                body.Append(Problem(view, T));
                body.Append("""<ul class="consent">""");
                if (view.Scopes.Contains(LinkingScopes.CheckoutManage))
                {
                    body.Append(Item(T("consent.checkout")));
                    body.Append(Item(T("consent.addresses")));
                    body.Append(Item(T("consent.cards")));
                }

                body.Append("</ul>");
                body.Append(CultureInfo.InvariantCulture, $"""
                    <p class="note">{T("consent.note")}</p>
                    <form method="post" action="{action}/consent" class="decision">
                      <button class="button primary" type="submit" name="decision" value="allow">{T("consent.allow")}</button>
                      <button class="button secondary" type="submit" name="decision" value="deny">{T("consent.deny")}</button>
                    </form>
                    """);
                var who = $"""
                    <div class="who"><span class="phone">{Html.Encode(view.MaskedPhone ?? string.Empty)}</span><span class="stamp cleared caps">{T("consent.verified")}</span></div>
                    """;
                return Page(view, title, T("consent.intro"), 3, body.ToString(), basePath, who);

            default:
                title = T("ended.title");
                var reason = view.Problem is { } problem && problem != SignInProblem.Ended ? T("problem." + problem.Key) : T("ended.intro");
                var stamp = $"""<div class="who"><span class="stamp void caps">{T("ended.stamp")}</span></div>""";
                return Page(view, title, reason, step: null, string.Empty, basePath, stamp);
        }
    }

    /// <summary>A sign-in that never started: the request could not be trusted, so there is nowhere to send the shopper back to.</summary>
    public static string RenderError(SignInProblem problem, string locale)
    {
        string T(string key) => SignInTexts.Get(locale, key);
        return Document(
            locale,
            T("error.title"),
            post: $"""<header class="post on-navy"><p class="post-store">{Mark()}</p></header>""",
            sheet: $"""
                <section class="sheet" aria-labelledby="title">
                  <div class="sheet-head">
                    <h1 id="title">{T("error.title")}</h1>
                    <p class="intro">{T("problem." + problem.Key)} {T("error.intro")}</p>
                  </div>
                </section>
                """,
            foot: string.Empty);
    }

    private static string Page(SignInView view, string title, string intro, int? step, string body, string basePath, string? afterIntro = null)
    {
        string T(string key) => Fill(SignInTexts.Get(view.Locale, key), view);
        var self = $"{basePath}/{view.Id}";
        var lang = Languages(view.Locale, self, "lang");
        var post = $"""
            <header class="post on-navy">
              <div>
                <p class="post-store">{Html.Encode(view.StoreName)}</p>
                <p class="post-for">{T("for")}</p>
              </div>
              {lang}
              <p class="post-foot secured">{Mark()}{T("secured")}</p>
            </header>
            """;
        var steps = step is { } current ? Steps(view.Locale, current) : string.Empty;
        var sheet = $"""
            <section class="sheet" aria-labelledby="title">
              <div class="sheet-head">
                {steps}
                <h1 id="title">{title}</h1>
                <p class="intro">{intro}</p>
                {afterIntro}
              </div>
              {(body.Length > 0 ? $"""<div class="perforation" aria-hidden="true"></div><div class="sheet-body">{body}</div>""" : string.Empty)}
            </section>
            """;
        var links = new StringBuilder();
        if (Safe(view.PrivacyUrl) is { } privacy)
        {
            links.Append(CultureInfo.InvariantCulture, $"""<a href="{Attr(privacy)}" rel="noopener" target="_blank">{T("privacy")}</a>""");
        }

        if (Safe(view.TermsUrl) is { } terms)
        {
            links.Append(CultureInfo.InvariantCulture, $"""<a href="{Attr(terms)}" rel="noopener" target="_blank">{T("terms")}</a>""");
        }

        var foot = $"""
            <footer class="foot">
              <span class="secured">{Mark()}{T("secured")}</span>
              {(links.Length > 0 ? $"<nav>{links}</nav>" : string.Empty)}
            </footer>
            """;
        return Document(view.Locale, $"{title} · {view.StoreName}", post, Languages(view.Locale, self, "lang work-lang") + sheet, foot, withScript: view.Step == SignInStep.Code);
    }

    private static string Document(string locale, string title, string post, string sheet, string foot, bool withScript = false) => $"""
        <!doctype html>
        <html lang="{locale}">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <meta name="robots" content="noindex, nofollow">
        <meta name="color-scheme" content="light">
        <title>{Attr(title)}</title>
        <link rel="stylesheet" href="/oauth/assets/signin.css?v={AssetVersion}">
        {(withScript ? $"""<script src="/oauth/assets/signin.js?v={AssetVersion}" defer></script>""" : string.Empty)}
        </head>
        <body>
        {post}
        <main class="work">
        {sheet}
        {foot}
        </main>
        </body>
        </html>
        """;

    private static string Steps(string locale, int current)
    {
        var names = new[] { "step.phone", "step.code", "step.consent" };
        var items = names.Select((key, i) =>
        {
            var n = i + 1;
            var state = n < current ? "done" : n == current ? "current" : "todo";
            var aria = n == current ? " aria-current=\"step\"" : string.Empty;
            return $"""<li class="{state}"{aria}><span class="bar" aria-hidden="true"></span><span><span class="num">{n}</span> {SignInTexts.Get(locale, key)}</span></li>""";
        });
        var label = SignInTexts.Get(locale, "steps.label").Replace("{n}", current.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        return $"""<ol class="steps" aria-label="{Attr(label)}">{string.Concat(items)}</ol>""";
    }

    private static string Languages(string locale, string self, string cssClass)
    {
        string Link(string code, string label, string name) =>
            $"""<a href="{self}?lang={code}" lang="{code}" hreflang="{code}" aria-label="{name}"{(locale == code ? " aria-current=\"true\"" : string.Empty)}>{label}</a>""";
        return $"""<nav class="{cssClass}" aria-label="{Attr(SignInTexts.Get(locale, "lang.label"))}">{Link("en", "EN", "English")}{Link("ka", "ქა", "ქართული")}</nav>""";
    }

    private static string Problem(SignInView view, Func<string, string> t) =>
        view.Problem is { } problem
            ? $"""<div class="alert" role="alert" id="problem">{AlertIcon}<p>{t("problem." + problem.Key)}</p></div>"""
            : string.Empty;

    private static bool IsPhoneProblem(SignInView view) =>
        view.Problem is { } p && (p == SignInProblem.PhoneInvalid || p == SignInProblem.NoAccount || p == SignInProblem.NoEmail || p == SignInProblem.SmsFailed
            || p == SignInProblem.PhoneCountry);

    private static string Item(string text) => $"""<li>{CheckIcon}<span>{text}</span></li>""";

    /// <summary>Replaces the placeholders with encoded values; the text itself is the page's own.</summary>
    private static string Fill(string text, SignInView view) => Html.Encode(text)
        .Replace("{agent}", $"<strong>{Html.Encode(view.ClientName)}</strong>", StringComparison.Ordinal)
        .Replace("{store}", Html.Encode(view.StoreName), StringComparison.Ordinal)
        .Replace("{phone}", $"<strong>{Html.Encode(view.MaskedPhone ?? string.Empty)}</strong>", StringComparison.Ordinal)
        .Replace("{email}", $"<strong>{Html.Encode(view.MaskedEmail ?? string.Empty)}</strong>", StringComparison.Ordinal)
        .Replace("{n}", view.CodeLength.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);

    /// <summary>An attribute value: markup stripped, then encoded.</summary>
    private static string Attr(string value) => Html.Encode(System.Text.RegularExpressions.Regex.Replace(System.Net.WebUtility.HtmlDecode(value), "<[^>]+>", string.Empty));

    private static string? Safe(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" ? uri.AbsoluteUri : null;

    /// <summary>The border-post mark of UCP Integrator: two posts and a raised barrier.</summary>
    private static string Mark() =>
        """<svg aria-hidden="true" viewBox="0 0 28 28" fill="none" stroke="currentColor" stroke-width="2.25"><path d="M5 25V9M23 25V9" stroke-linecap="square"/><path d="M5 13 24 5.5" stroke-linecap="square"/><path d="M2 25h24" stroke-linecap="square"/></svg>""";

    private const string AlertIcon =
        """<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="M12 8v4M12 16h.01"/></svg>""";

    private const string CheckIcon =
        """<svg aria-hidden="true" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 6 9 17l-5-5"/></svg>""";
}
