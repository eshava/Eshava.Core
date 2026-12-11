using System;

namespace Eshava.Core.Security.Cryptography.Interfaces
{
	/// <summary>
	/// Encrypts a value bound to the place it belongs to: a purpose naming the field and the id of the record holding it.
	/// Both are authenticated with the value without being stored in it, so a value copied into another field
	/// or another record fails to decrypt instead of being read there.
	/// </summary>
	public interface IBoundSymmetricCryptographyEngine
	{
		string Type { get; }

		/// <param name="input">The plaintext.</param>
		/// <param name="purpose">The field the value belongs to, for example "servicehook.secret": 1 to 100 characters of [a-z0-9._-].</param>
		/// <param name="recordId">The id of the record holding the value, never <see cref="Guid.Empty"/>.</param>
		byte[] Encrypt(string input, string purpose, Guid recordId);

		/// <param name="encryptedData">A value written by <see cref="Encrypt"/>.</param>
		/// <param name="purpose">The purpose it was encrypted for.</param>
		/// <param name="recordId">The record id it was encrypted for.</param>
		string Decrypt(byte[] encryptedData, string purpose, Guid recordId);
	}
}