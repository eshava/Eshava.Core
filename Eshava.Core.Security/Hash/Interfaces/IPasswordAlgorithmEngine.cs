namespace Eshava.Core.Security.Hash.Interfaces
{
	/// <summary>
	/// Hashes and verifies passwords and generated secrets. Every hash carries its scheme as a prefix:
	/// <c>$pbkdf2-sha256$&lt;iterations&gt;$&lt;base64&gt;</c> for a password, <c>$sha256$&lt;base64&gt;</c> for a secret.
	/// A value without a recognised prefix never verifies.
	/// </summary>
	public interface IPasswordAlgorithmEngine
	{
		/// <summary>
		/// Hashes a password a person chose: PBKDF2 with HMAC-SHA256 and a work factor.
		/// </summary>
		(string HashBase64, string SaltBase64) Hash(string password);

		/// <summary>
		/// Verifies a password against a hash written by <see cref="Hash(string)"/>.
		/// </summary>
		bool Verify(string password, string hashBase64, string saltBase64);

		/// <summary>
		/// Hashes a long random secret the system generated: a salted SHA-256 without a work factor, since the
		/// secret's length is what protects it.
		/// </summary>
		(string HashBase64, string SaltBase64) HashSecret(string secret);

		/// <summary>
		/// Verifies a secret against a hash written by <see cref="HashSecret(string)"/>.
		/// </summary>
		bool VerifySecret(string secret, string hashBase64, string saltBase64);
	}
}