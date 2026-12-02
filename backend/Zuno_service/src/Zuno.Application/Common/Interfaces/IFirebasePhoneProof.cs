namespace Zuno.Application.Common.Interfaces;

/// <summary>
/// Checks the proof Firebase gives the app once the person typed the right SMS code: a token Google
/// signed for this project, naming the phone number it confirmed.
/// </summary>
public interface IFirebasePhoneProof
{
    /// <summary>
    /// The 10-digit mobile the token proves. Throws a <c>DomainException</c> the person can read when
    /// the token is not genuine, is for another project, or is too old.
    /// </summary>
    Task<string> VerifiedPhoneAsync(string idToken, CancellationToken cancellationToken);
}
