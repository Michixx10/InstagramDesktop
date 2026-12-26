namespace InstagramDesktop.Core.Models;

public enum SessionState
{
    Starting,
    SignedOut,
    SigningIn,

    /// <summary>Instagram wants the user to confirm something on its own page before going on.</summary>
    SecurityCheck,
    SignedIn,

    /// <summary>The web view could not start, so there is no way to sign in.</summary>
    Unavailable,
}
