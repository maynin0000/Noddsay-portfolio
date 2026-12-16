namespace Noddsay.Networking.Dtos
{
    public sealed class GoogleStartRequest { public string redirectUri, codeChallenge; }
    public sealed class GoogleStartResponse { public string attemptToken, authorizationUrl, state, expiresAt; }
    public sealed class GoogleExchangeRequest { public string attemptToken, state, code, codeVerifier; }
    public sealed class GoogleExchangeResponse
    {
        public string status, registrationToken, email, expiresAt;
        public AuthSession session;
        [Newtonsoft.Json.JsonIgnore] internal long localIdentityVersion;
    }
    public sealed class GoogleRegisterRequest { public string registrationToken, displayName; }
    public sealed class GoogleLinkRequest { public string registrationToken, password; }
}
