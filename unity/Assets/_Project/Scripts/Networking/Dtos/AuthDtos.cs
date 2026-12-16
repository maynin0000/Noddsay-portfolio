namespace Noddsay.Networking.Dtos
{
    public sealed class RegisterRequest { public string email, password, displayName; public override string ToString() => "RegisterRequest[redacted]"; }
    public sealed class LoginRequest { public string email, password; public override string ToString() => "LoginRequest[redacted]"; }
    public sealed class RefreshRequest { public string refreshToken; public override string ToString() => "RefreshRequest[redacted]"; }
    public sealed class User { public string userId, email, displayName, createdAt; }
    public sealed class AuthSession
    {
        public User user;
        public string tokenType, accessToken, accessTokenExpiresAt, refreshToken, refreshTokenExpiresAt;
        public override string ToString() => "AuthSession[redacted]";
    }
}
