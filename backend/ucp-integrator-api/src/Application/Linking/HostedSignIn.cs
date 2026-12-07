using Microsoft.Extensions.Logging;
using UcpIntegrator.Application.Abstractions.Commerce;
using UcpIntegrator.Application.Abstractions.Email;
using UcpIntegrator.Application.Abstractions.Commerce.Inputs;
using UcpIntegrator.Application.Abstractions.Linking;
using UcpIntegrator.Application.Abstractions.Persistence;
using UcpIntegrator.Application.Abstractions.Sms;
using UcpIntegrator.BuildingBlocks.Results;
using UcpIntegrator.Domain.Agents;
using UcpIntegrator.Domain.Linking;
using UcpIntegrator.Domain.Store;

namespace UcpIntegrator.Application.Linking;

/// <summary>
/// The shopper's side of identity linking (ADR-0008, ADR-0015): validates the agent's authorization request, texts a
/// one-time code to the phone of their store account, finds them on the platform, asks for consent and hands the
/// agent an authorization code. Every step is bound to the browser that started the sign-in.
/// </summary>
public sealed partial class HostedSignIn(
    IdentityLinkingReadiness readiness,
    IOAuthClientRepository clients,
    IAgentRepository agents,
    IAuthorizationRequestRepository requests,
    IStoreSettingsRepository storeSettings,
    IActiveConnector connector,
    IIdentityLinkRepository links,
    ISmsSender sms,
    IEmailSender email,
    IPhoneThrottle throttle,
    ILinkingProtector protector,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<HostedSignIn> logger)
{
    private static readonly TimeSpan ThrottleWindow = TimeSpan.FromHours(1);

    /// <summary>How often one guess is judged again after losing a race to save.</summary>
    private const int VerifyTries = 3;

    /// <summary>Validates <c>GET /oauth/authorize</c> (RFC 6749 §4.1.1, RFC 7636, UCP identity linking).</summary>
    /// <param name="issuer">Added as <c>iss</c> to error redirects (RFC 9207).</param>
    public async Task<AuthorizeOutcome> StartAsync(AuthorizeParameters p, string browserBindingHash, string issuer, CancellationToken cancellationToken)
    {
        // Until the client and its redirect URI are known good, nothing is redirected anywhere (RFC 6749 §4.1.2.1).
        if (!OAuthClientId.TryParse(p.ClientId, out var clientId) || await clients.GetAsync(clientId, cancellationToken) is not { IsActive: true } client)
        {
            return new AuthorizeOutcome.ShowError(SignInProblem.UnknownClient);
        }

        if (!client.AllowsRedirect(p.RedirectUri))
        {
            return new AuthorizeOutcome.ShowError(SignInProblem.BadRedirect);
        }

        var redirectUri = p.RedirectUri!;
        AuthorizeOutcome Fail(string error, string description) =>
            new AuthorizeOutcome.RedirectTo(AuthorizationResponses.Error(redirectUri, error, description, p.State, issuer));

        if (!(await readiness.StatusAsync(cancellationToken)).Active)
        {
            return Fail("temporarily_unavailable", "This store does not offer account linking right now.");
        }

        if (await agents.GetAsync(client.AgentId, cancellationToken) is not { Status: AgentStatus.Allowed })
        {
            return Fail("unauthorized_client", "The store does not accept this agent.");
        }

        if (p.ResponseType != "code")
        {
            return Fail("unsupported_response_type", "Only response_type=code is supported.");
        }

        if (p.CodeChallengeMethod != "S256" || !LinkingCrypto.IsValidChallenge(p.CodeChallenge))
        {
            return Fail("invalid_request", "PKCE with code_challenge_method=S256 is required.");
        }

        if (p.State is { Length: > AuthorizationRequest.MaxStateLength })
        {
            return Fail("invalid_request", "state is too long.");
        }

        var scopes = LinkingScopes.Parse(p.Scope);
        if (scopes is null || scopes.Count == 0)
        {
            return Fail("invalid_scope", "Request one or more of: " + LinkingScopes.Join(LinkingScopes.Supported));
        }

        var request = AuthorizationRequest.Start(
            client, redirectUri, scopes, p.State, p.CodeChallenge!, SignInLocales.Pick(p.UiLocales), browserBindingHash, clock.GetUtcNow());
        requests.Add(request);
        var saved = await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
        return saved.IsSuccess ? new AuthorizeOutcome.Started(request.Id) : new AuthorizeOutcome.ShowError(SignInProblem.Unavailable);
    }

    /// <returns>The page to show, or null when there is no such sign-in for this browser.</returns>
    public async Task<SignInView?> ViewAsync(AuthorizationRequestId id, string browserBindingHash, string? locale, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return null;
        }

        if (SignInLocales.Normalize(locale) is { } chosen && chosen != request.Locale)
        {
            request.ChangeLocale(chosen, clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
        }

        return await RenderAsync(request, problem: null, cancellationToken);
    }

    public async Task<SignInView?> SendCodeAsync(AuthorizationRequestId id, string browserBindingHash, string? phoneInput, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return null;
        }

        var status = await readiness.StatusAsync(cancellationToken);
        if (!status.Active)
        {
            return await RenderAsync(request, SignInProblem.Unavailable, cancellationToken);
        }

        var settings = status.Settings;
        var phone = phoneInput is null && request.SealedPhone is { } sealedPhone
            ? protector.Open(sealedPhone, LinkedProfiles.PhonePurpose)
            : PhoneNumbers.Normalize(phoneInput);
        if (phone is null)
        {
            return await RenderAsync(request, SignInProblem.PhoneInvalid, cancellationToken);
        }

        if (!settings.AllowsCountry(phone))
        {
            return await RenderAsync(request, SignInProblem.PhoneCountry, cancellationToken);
        }

        var now = clock.GetUtcNow();
        var phoneHash = protector.HashPhone(phone);
        var since = now - ThrottleWindow;
        if (await throttle.CountAsync(phoneHash, PhoneEventKind.CodeSent, since, cancellationToken) >= settings.MaxCodesPerPhonePerHour
            || await throttle.CountAsync(phoneHash, PhoneEventKind.CodeFailed, since, cancellationToken) >= settings.MaxCodesPerPhonePerHour)
        {
            return await RenderAsync(request, SignInProblem.PhoneThrottled, cancellationToken);
        }

        // Every text costs money, and anyone can ask for one: the hour's total is capped whatever the phones are.
        if (await throttle.CountAllAsync(PhoneEventKind.CodeSent, since, cancellationToken) >= settings.MaxSmsPerHour)
        {
            LogSmsBudgetSpent(logger, settings.MaxSmsPerHour);
            return await RenderAsync(request, SignInProblem.SmsBudget, cancellationToken);
        }

        var allowed = request.CanSendCode(phoneHash, settings.ResendCooldown, now);
        if (allowed.IsFailure)
        {
            return await RenderAsync(request, SignInProblem.From(allowed.Error), cancellationToken);
        }

        // Recorded first, texted after. Saving the code is checked against the sign-in's revision, so of two sends racing
        // on one sign-in only one gets through; the phone's event is recorded before the hourly cap is counted again, so
        // racing sign-ins for one phone cannot pass it together either. A code that is not delivered is withdrawn.
        var otp = LinkingCrypto.NewOtp(settings.CodeLength);
        var recorded = request.CodeSent(
            phoneHash, protector.Seal(phone, LinkedProfiles.PhonePurpose), PhoneNumbers.Mask(phone), OtpHash(request.Id, otp), settings.CodeLifetime,
            settings.ResendCooldown, now);
        if (recorded.IsFailure)
        {
            return await RenderAsync(request, SignInProblem.From(recorded.Error), cancellationToken);
        }

        if ((await unitOfWork.SaveChangesAsync(LinkingFlowErrors.ResendTooSoon, cancellationToken)).IsFailure)
        {
            return await RenderAsync(request, SignInProblem.From(LinkingFlowErrors.ResendTooSoon), cancellationToken);
        }

        await throttle.RecordAsync(phoneHash, PhoneEventKind.CodeSent, now, cancellationToken);
        if (await throttle.CountAsync(phoneHash, PhoneEventKind.CodeSent, since, cancellationToken) > settings.MaxCodesPerPhonePerHour)
        {
            return await WithdrawCodeAsync(request, SignInProblem.PhoneThrottled, cancellationToken);
        }

        if (await throttle.CountAllAsync(PhoneEventKind.CodeSent, since, cancellationToken) > settings.MaxSmsPerHour)
        {
            LogSmsBudgetSpent(logger, settings.MaxSmsPerHour);
            return await WithdrawCodeAsync(request, SignInProblem.SmsBudget, cancellationToken);
        }

        // The text names the agent: a shopper talked into reading out a code can see what it would be used for.
        var client = await clients.GetAsync(request.ClientId, cancellationToken);
        var store = (await storeSettings.GetAsync(cancellationToken))?.Profile ?? StoreProfile.Default;
        var text = SmsTexts.Otp(request.Locale, store.Name, client?.Name ?? string.Empty, otp, (int)Math.Ceiling(settings.CodeLifetime.TotalMinutes));
        var sent = await sms.SendAsync(new SmsMessage(phone, settings.SmsSender!, text, "otp"), cancellationToken);
        if (sent.IsFailure)
        {
            LogSmsFailed(logger, sent.Error.Code);
            return await WithdrawCodeAsync(request, SignInProblem.SmsFailed, cancellationToken);
        }

        return await RenderAsync(request, problem: null, cancellationToken);
    }

    private async Task<SignInView> WithdrawCodeAsync(AuthorizationRequest request, SignInProblem problem, CancellationToken cancellationToken)
    {
        request.CodeNotDelivered(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
        return await RenderAsync(request, problem, cancellationToken);
    }

    public async Task<SignInView?> VerifyCodeAsync(AuthorizationRequestId id, string browserBindingHash, string? codeInput, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return null;
        }

        var status = await readiness.StatusAsync(cancellationToken);
        var code = new string([.. (codeInput ?? string.Empty).Where(char.IsAsciiDigit)]);
        if (!status.Active || await connector.GetAsync(cancellationToken) is not { Customer: { } customers })
        {
            return await RenderAsync(request, SignInProblem.Unavailable, cancellationToken);
        }

        // A guess is answered only once its outcome is saved. Saving is checked against the sign-in's revision, so of
        // several guesses sent at once exactly one is counted and answered at a time; one that lost the race is judged
        // again against the sign-in as it now stands, and after a few lost races is told nothing about its code. Wrong
        // codes sent in parallel therefore cannot get more answers than the attempt limit allows.
        for (var attempt = 1; ; attempt++)
        {
            var now = clock.GetUtcNow();

            // The attempt limit is per sign-in; this one is per phone, across every sign-in guessing at its codes.
            if (request.PhoneHash is { } guessedPhone
                && await throttle.CountAsync(guessedPhone, PhoneEventKind.CodeFailed, now - ThrottleWindow, cancellationToken) >= status.Settings.MaxCodeAttempts)
            {
                return await RenderAsync(request, SignInProblem.PhoneWrongCodes, cancellationToken);
            }

            SignInProblem? answer;
            (string To, string Code)? emailCode = null;
            var verified = request.VerifyCode(OtpHash(request.Id, code), status.Settings.MaxCodeAttempts, now);
            if (verified.IsFailure)
            {
                if (verified.Error != LinkingFlowErrors.CodeWrong && verified.Error != LinkingFlowErrors.TooManyAttempts)
                {
                    return await RenderAsync(request, SignInProblem.From(verified.Error), cancellationToken);
                }

                answer = SignInProblem.From(verified.Error);
            }
            else
            {
                var phone = protector.Open(request.SealedPhone!, LinkedProfiles.PhonePurpose);
                var found = phone is null ? null : await customers.FindByPhoneAsync(new FindCustomerByPhoneInput(phone), cancellationToken);
                if (found is null || found.IsFailure)
                {
                    // Nothing is saved: the code stays good, so the shopper can try again once the store answers.
                    LogLookupFailed(logger, found?.Error.Code ?? "unsealable_phone");
                    await requests.ReloadAsync(request, cancellationToken);
                    return await RenderAsync(request, SignInProblem.Unavailable, cancellationToken);
                }

                answer = null;
                if (found.Value is not { } customer || string.IsNullOrWhiteSpace(customer.Ref))
                {
                    request.PhoneHasNoAccount(now);
                    answer = SignInProblem.NoAccount;
                }
                else if (await links.FindActiveAsync(request.ClientId, customer.Ref, cancellationToken) is not null)
                {
                    // This customer already confirmed a link with this agent: linking again needs the phone only.
                    request.PhoneProven(customer.Ref, protector.Seal(LinkedProfile.From(customer, phone!)), now);
                }
                else if (string.IsNullOrWhiteSpace(customer.Email) || !IdentityLinkingSettings.IsValidEmail(customer.Email.Trim()))
                {
                    // The store never verified the phone, and without an address there is nothing to confirm the account with.
                    request.PhoneHasNoAccount(now);
                    answer = SignInProblem.NoEmail;
                }
                else
                {
                    // The phone on a store account is whatever was typed at some checkout. A first link also takes a
                    // code emailed to the account's own address (ADR-0008, security review H2).
                    emailCode = (customer.Email.Trim(), LinkingCrypto.NewOtp(status.Settings.CodeLength));
                    request.PhoneProvenAwaitingEmail(
                        customer.Ref, protector.Seal(LinkedProfile.From(customer, phone!)), EmailAddresses.Mask(emailCode.Value.To),
                        EmailOtpHash(request.Id, emailCode.Value.Code), status.Settings.CodeLifetime, now);
                }
            }

            if ((await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken)).IsSuccess)
            {
                if (verified.IsFailure)
                {
                    await throttle.RecordAsync(request.PhoneHash!, PhoneEventKind.CodeFailed, now, cancellationToken);
                }

                return emailCode is { } pending
                    ? await EmailCodeAsync(request, status.Settings, pending.To, pending.Code, cancellationToken)
                    : await RenderAsync(request, answer, cancellationToken);
            }

            // Another request changed this sign-in first: nothing of this guess was saved, so nothing of it is told.
            await requests.ReloadAsync(request, cancellationToken);
            if (attempt == VerifyTries)
            {
                return await RenderAsync(request, SignInProblem.TryAgain, cancellationToken);
            }
        }
    }

    /// <summary>Emails a fresh confirmation code, after the cooldown.</summary>
    public async Task<SignInView?> ResendEmailCodeAsync(AuthorizationRequestId id, string browserBindingHash, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return null;
        }

        var status = await readiness.StatusAsync(cancellationToken);
        if (!status.Active)
        {
            return await RenderAsync(request, SignInProblem.Unavailable, cancellationToken);
        }

        var to = request.SealedProfile is { } sealedProfile ? protector.OpenProfile(sealedProfile)?.Email : null;
        var code = LinkingCrypto.NewOtp(status.Settings.CodeLength);
        var recorded = to is null
            ? Result.Failure(LinkingFlowErrors.NotOpen)
            : request.EmailCodeSent(EmailOtpHash(request.Id, code), status.Settings.CodeLifetime, status.Settings.ResendCooldown, clock.GetUtcNow());
        if (recorded.IsFailure)
        {
            return await RenderAsync(request, SignInProblem.From(recorded.Error), cancellationToken);
        }

        if ((await unitOfWork.SaveChangesAsync(LinkingFlowErrors.ResendTooSoon, cancellationToken)).IsFailure)
        {
            await requests.ReloadAsync(request, cancellationToken);
            return await RenderAsync(request, SignInProblem.ResendTooSoon, cancellationToken);
        }

        return await EmailCodeAsync(request, status.Settings, to!, code, cancellationToken);
    }

    /// <summary>Checks the emailed code; answered only once its outcome is saved, as the texted code is.</summary>
    public async Task<SignInView?> VerifyEmailCodeAsync(AuthorizationRequestId id, string browserBindingHash, string? codeInput, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return null;
        }

        var status = await readiness.StatusAsync(cancellationToken);
        if (!status.Active)
        {
            return await RenderAsync(request, SignInProblem.Unavailable, cancellationToken);
        }

        var code = new string([.. (codeInput ?? string.Empty).Where(char.IsAsciiDigit)]);
        for (var attempt = 1; ; attempt++)
        {
            var now = clock.GetUtcNow();

            // A new sign-in starts with its own attempts at the emailed code. Wrong ones count against the phone as
            // wrong texted codes do, so starting over does not buy more guesses at an account's email code.
            if (request.PhoneHash is { } guessedPhone
                && await throttle.CountAsync(guessedPhone, PhoneEventKind.CodeFailed, now - ThrottleWindow, cancellationToken) >= status.Settings.MaxCodeAttempts)
            {
                return await RenderAsync(request, SignInProblem.PhoneWrongCodes, cancellationToken);
            }

            var verified = request.VerifyEmailCode(EmailOtpHash(request.Id, code), status.Settings.MaxCodeAttempts, now);
            if (verified.IsFailure && verified.Error != LinkingFlowErrors.CodeWrong && verified.Error != LinkingFlowErrors.TooManyAttempts)
            {
                return await RenderAsync(request, SignInProblem.From(verified.Error), cancellationToken);
            }

            if ((await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken)).IsSuccess)
            {
                if (verified.IsFailure && request.PhoneHash is { } failedPhone)
                {
                    await throttle.RecordAsync(failedPhone, PhoneEventKind.CodeFailed, now, cancellationToken);
                }

                return await RenderAsync(request, verified.IsFailure ? SignInProblem.From(verified.Error) : null, cancellationToken);
            }

            await requests.ReloadAsync(request, cancellationToken);
            if (attempt == VerifyTries)
            {
                return await RenderAsync(request, SignInProblem.TryAgain, cancellationToken);
            }
        }
    }

    /// <summary>Emails the code already recorded on the sign-in. One that does not leave is withdrawn, so another can be asked for at once.</summary>
    private async Task<SignInView> EmailCodeAsync(
        AuthorizationRequest request, IdentityLinkingSettings settings, string to, string code, CancellationToken cancellationToken)
    {
        var client = await clients.GetAsync(request.ClientId, cancellationToken);
        var store = (await storeSettings.GetAsync(cancellationToken))?.Profile ?? StoreProfile.Default;
        var (subject, text) = EmailTexts.LinkCode(
            request.Locale, store.Name, client?.Name ?? string.Empty, code, (int)Math.Ceiling(settings.CodeLifetime.TotalMinutes));
        var sent = await email.SendAsync(new EmailMessage(to, settings.EmailSender!, store.Name, subject, text, "link_code"), cancellationToken);
        if (sent.IsSuccess)
        {
            return await RenderAsync(request, problem: null, cancellationToken);
        }

        LogEmailFailed(logger, sent.Error.Code);
        request.EmailCodeNotDelivered(clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
        return await RenderAsync(request, SignInProblem.EmailFailed, cancellationToken);
    }

    public async Task<SignInView?> ChangePhoneAsync(AuthorizationRequestId id, string browserBindingHash, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return null;
        }

        var changed = request.ChangePhone(clock.GetUtcNow());
        if (changed.IsSuccess)
        {
            await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
        }

        return await RenderAsync(request, changed.IsFailure ? SignInProblem.From(changed.Error) : null, cancellationToken);
    }

    /// <summary>The shopper allows or denies the agent. Returns where to send the browser: the agent's redirect URI.</summary>
    public async Task<Result<string>> DecideAsync(
        AuthorizationRequestId id, string browserBindingHash, bool allow, string issuer, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(id, browserBindingHash, cancellationToken);
        if (request is null)
        {
            return LinkingFlowErrors.NotOpen;
        }

        var now = clock.GetUtcNow();
        if (!allow)
        {
            var denied = request.Deny(now);
            if (denied.IsFailure)
            {
                return denied.Error;
            }

            await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
            return AuthorizationResponses.Error(request.RedirectUri, "access_denied", "The shopper did not allow linking.", request.State, issuer);
        }

        if (!(await readiness.StatusAsync(cancellationToken)).Active)
        {
            return LinkingFlowErrors.NotOpen;
        }

        var code = LinkingCrypto.NewSecret(LinkingCrypto.AuthorizationCodePrefix);
        var approved = request.Approve(LinkingCrypto.Sha256Hex(code), now);
        if (approved.IsFailure)
        {
            return approved.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(LinkingFlowErrors.NotOpen, cancellationToken);
        return saved.IsFailure ? saved.Error : AuthorizationResponses.Code(request.RedirectUri, code, request.State, issuer);
    }

    private async Task<AuthorizationRequest?> LoadAsync(AuthorizationRequestId id, string browserBindingHash, CancellationToken cancellationToken) =>
        await requests.GetAsync(id, cancellationToken) is { } request && request.IsBoundTo(browserBindingHash) ? request : null;

    private async Task<SignInView> RenderAsync(AuthorizationRequest request, SignInProblem? problem, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var client = await clients.GetAsync(request.ClientId, cancellationToken);
        var store = (await storeSettings.GetAsync(cancellationToken))?.Profile ?? StoreProfile.Default;
        var settings = (await readiness.StatusAsync(cancellationToken)).Settings;
        var step = !request.IsOpen(now)
            ? SignInStep.Ended
            : request.Status switch
            {
                AuthorizationRequestStatus.AwaitingPhone => SignInStep.Phone,
                AuthorizationRequestStatus.AwaitingCode => SignInStep.Code,
                AuthorizationRequestStatus.AwaitingEmailCode => SignInStep.Email,
                _ => SignInStep.Consent,
            };
        var resendAt = step switch
        {
            SignInStep.Code => request.NextCodeAllowedAt(settings.ResendCooldown),
            SignInStep.Email => request.NextEmailCodeAllowedAt(settings.ResendCooldown),
            _ => null,
        };
        return new SignInView(
            request.Id, step, request.Locale, client?.Name ?? string.Empty, store.Name, store.PrivacyUrl, store.TermsUrl, request.MaskedPhone, request.Scopes,
            settings.CodeLength, resendAt is { } at && at > now ? (int)Math.Ceiling((at - now).TotalSeconds) : 0,
            problem ?? (request.Status == AuthorizationRequestStatus.Failed ? SignInProblem.TooManyAttempts : null),
            request.RedirectUri,
            request.MaskedEmail);
    }

    /// <summary>Keyed apart from the texted code, so neither code can stand in for the other.</summary>
    private string EmailOtpHash(AuthorizationRequestId id, string code) => protector.KeyedHash($"{id}:email:{code}", LinkedProfiles.OtpPurpose);

    private string OtpHash(AuthorizationRequestId id, string code) => protector.KeyedHash($"{id}:{code}", LinkedProfiles.OtpPurpose);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sign-in code could not be texted: {Code}")]
    private static partial void LogSmsFailed(ILogger logger, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The hourly limit of {Limit} sign-in texts is reached; no codes are texted until it clears")]
    private static partial void LogSmsBudgetSpent(ILogger logger, int limit);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Confirmation code could not be emailed: {Code}")]
    private static partial void LogEmailFailed(ILogger logger, string code);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Customer lookup by phone failed during sign-in: {Code}")]
    private static partial void LogLookupFailed(ILogger logger, string code);
}
