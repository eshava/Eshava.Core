#if NET8_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Eshava.Core.Security.Cryptography.Constants;
using Eshava.Core.Security.Cryptography.Interfaces;
using Eshava.Core.Security.Cryptography.Models;

namespace Eshava.Core.Security.Cryptography
{
	/// <summary>
	/// AES-GCM with a random nonce per value and a key id stored in every value.
	/// Layout: magic (3 bytes), key id length (1 byte), key id (ASCII), nonce (12 bytes), ciphertext, tag (16 bytes).
	/// Magic, length and key id are authenticated as associated data.
	/// An unbound value starts with the magic whose base64 is "ESG1", a value bound to a purpose and a record id
	/// with the one whose base64 is "ESB1"; for a bound value purpose and record id are part of the associated data.
	/// </summary>
	public class AesGcmEngine : ISymmetricCryptographyEngine, IBoundSymmetricCryptographyEngine
	{
		private const int KEY_SIZE = 32;
		private const int NONCE_SIZE = 12;
		private const int TAG_SIZE = 16;
		private const int MAGIC_SIZE = 3;
		private const int KEY_ID_MAX_LENGTH = 16;
		private const int PURPOSE_MAX_LENGTH = 100;
		private const int RECORD_ID_SIZE = 16;
		private static readonly byte[] _unboundMagic = { 0x11, 0x21, 0xB5 };
		private static readonly byte[] _boundMagic = { 0x11, 0x20, 0x75 };

		private readonly Dictionary<string, byte[]> _keys;
		private readonly string _activeKeyId;

		public AesGcmEngine(AesGcmSettings settings)
		{
			if (settings is null)
			{
				throw new ArgumentNullException(nameof(settings));
			}

			_keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
			foreach (var key in settings.Keys ?? new List<AesGcmKey>())
			{
				if (!IsValidKeyId(key.Id))
				{
					throw new ArgumentException($"The key id '{key.Id}' is invalid. Allowed are 1 to {KEY_ID_MAX_LENGTH} lower-case letters and digits.", nameof(settings));
				}

				if (_keys.ContainsKey(key.Id))
				{
					throw new ArgumentException($"The key id '{key.Id}' is given more than once.", nameof(settings));
				}

				_keys.Add(key.Id, DecodeKey(key));
			}

			if (!String.IsNullOrEmpty(settings.ActiveKeyId) && !_keys.ContainsKey(settings.ActiveKeyId))
			{
				throw new ArgumentException($"The active key id '{settings.ActiveKeyId}' names no key.", nameof(settings));
			}

			_activeKeyId = String.IsNullOrEmpty(settings.ActiveKeyId) ? null : settings.ActiveKeyId;
		}

		public string Type => SymmetricCryptographyEngineConstants.AESGCM;

		/// <summary>
		/// Whether an active key is set, which is what encrypting requires.
		/// </summary>
		public bool CanEncrypt => _activeKeyId is not null;

		/// <summary>
		/// Whether the value carries the header of the unbound format ("ESG1").
		/// Says nothing about whether it can be decrypted. A bound value is not in this format.
		/// </summary>
		public static bool IsAesGcmFormat(byte[] encryptedData)
		{
			return StartsWith(encryptedData, _unboundMagic);
		}

		/// <summary>
		/// Whether the value carries the header of the bound format ("ESB1").
		/// Says nothing about whether it can be decrypted.
		/// </summary>
		public static bool IsBoundAesGcmFormat(byte[] encryptedData)
		{
			return StartsWith(encryptedData, _boundMagic);
		}

		/// <summary>
		/// Returns a fresh 256-bit key and an empty IV. The settings are never changed, whatever <paramref name="overwriteInstanceKeys"/> says:
		/// a key ring is not one key, so a new key is added to the configuration under an id of its own.
		/// </summary>
		public (byte[] IV, byte[] Key) GenerateKeys(bool overwriteInstanceKeys)
		{
			return (Array.Empty<byte>(), RandomNumberGenerator.GetBytes(KEY_SIZE));
		}

		public byte[] Encrypt(string input)
		{
			return Encrypt(input, _unboundMagic, Array.Empty<byte>());
		}

		public string Decrypt(byte[] encryptedData)
		{
			return Decrypt(encryptedData, _unboundMagic, Array.Empty<byte>());
		}

		public byte[] Encrypt(string input, string purpose, Guid recordId)
		{
			return Encrypt(input, _boundMagic, CreateContext(purpose, recordId));
		}

		public string Decrypt(byte[] encryptedData, string purpose, Guid recordId)
		{
			return Decrypt(encryptedData, _boundMagic, CreateContext(purpose, recordId));
		}

		private byte[] Encrypt(string input, byte[] magic, byte[] context)
		{
			if (input is null)
			{
				throw new ArgumentNullException(nameof(input));
			}

			if (_activeKeyId is null)
			{
				throw new InvalidOperationException("No active key id is set, so nothing can be encrypted.");
			}

			var keyId = Encoding.ASCII.GetBytes(_activeKeyId);
			var plaintext = Encoding.Unicode.GetBytes(input);
			var headerLength = MAGIC_SIZE + 1 + keyId.Length;
			var output = new byte[headerLength + NONCE_SIZE + plaintext.Length + TAG_SIZE];

			magic.CopyTo(output, 0);
			output[MAGIC_SIZE] = (byte)keyId.Length;
			keyId.CopyTo(output, MAGIC_SIZE + 1);

			var associatedData = CreateAssociatedData(output.AsSpan(0, headerLength), context);
			var nonce = output.AsSpan(headerLength, NONCE_SIZE);
			var ciphertext = output.AsSpan(headerLength + NONCE_SIZE, plaintext.Length);
			var tag = output.AsSpan(headerLength + NONCE_SIZE + plaintext.Length, TAG_SIZE);

			RandomNumberGenerator.Fill(nonce);

			using (var aesGcm = new AesGcm(_keys[_activeKeyId], TAG_SIZE))
			{
				aesGcm.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
			}

			return output;
		}

		private string Decrypt(byte[] encryptedData, byte[] magic, byte[] context)
		{
			if (encryptedData is null)
			{
				throw new ArgumentNullException(nameof(encryptedData));
			}

			if (!StartsWith(encryptedData, magic) || encryptedData.Length < MAGIC_SIZE + 1)
			{
				throw new CryptographicException(Object.ReferenceEquals(magic, _boundMagic)
					? "The value is not in the bound AES-GCM format."
					: "The value is not in the AES-GCM format.");
			}

			var keyIdLength = encryptedData[MAGIC_SIZE];
			var headerLength = MAGIC_SIZE + 1 + keyIdLength;
			if (keyIdLength < 1 || keyIdLength > KEY_ID_MAX_LENGTH || encryptedData.Length < headerLength + NONCE_SIZE + TAG_SIZE)
			{
				throw new CryptographicException("The value is not in the AES-GCM format.");
			}

			var keyId = Encoding.ASCII.GetString(encryptedData, MAGIC_SIZE + 1, keyIdLength);
			if (!_keys.TryGetValue(keyId, out var key))
			{
				throw new CryptographicException($"The value names the key id '{(IsValidKeyId(keyId) ? keyId : "?")}', which is not configured.");
			}

			var ciphertextLength = encryptedData.Length - headerLength - NONCE_SIZE - TAG_SIZE;
			var associatedData = CreateAssociatedData(encryptedData.AsSpan(0, headerLength), context);
			var nonce = encryptedData.AsSpan(headerLength, NONCE_SIZE);
			var ciphertext = encryptedData.AsSpan(headerLength + NONCE_SIZE, ciphertextLength);
			var tag = encryptedData.AsSpan(headerLength + NONCE_SIZE + ciphertextLength, TAG_SIZE);
			var plaintext = new byte[ciphertextLength];

			using (var aesGcm = new AesGcm(key, TAG_SIZE))
			{
				aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
			}

			return Encoding.Unicode.GetString(plaintext);
		}

		/// <summary>
		/// The purpose's length (1 byte), the purpose (ASCII) and the record id (16 bytes, big-endian).
		/// The length prefix keeps two different pairs from ever giving the same bytes.
		/// </summary>
		private static byte[] CreateContext(string purpose, Guid recordId)
		{
			CheckContext(purpose, recordId);

			var context = new byte[1 + purpose.Length + RECORD_ID_SIZE];
			context[0] = (byte)purpose.Length;
			Encoding.ASCII.GetBytes(purpose, 0, purpose.Length, context, 1);
			recordId.TryWriteBytes(context.AsSpan(1 + purpose.Length), bigEndian: true, out _);

			return context;
		}

		/// <summary>
		/// Throws unless the purpose is 1 to 100 characters of [a-z0-9._-] and the record id is not empty.
		/// </summary>
		internal static void CheckContext(string purpose, Guid recordId)
		{
			if (!IsValidPurpose(purpose))
			{
				throw new ArgumentException($"The purpose '{purpose}' is invalid. Allowed are 1 to {PURPOSE_MAX_LENGTH} characters of lower-case letters, digits, '.', '_' and '-'.", nameof(purpose));
			}

			if (recordId == Guid.Empty)
			{
				throw new ArgumentException("The record id must not be empty.", nameof(recordId));
			}
		}

		private static byte[] CreateAssociatedData(ReadOnlySpan<byte> header, byte[] context)
		{
			var associatedData = new byte[header.Length + context.Length];
			header.CopyTo(associatedData);
			context.CopyTo(associatedData, header.Length);

			return associatedData;
		}

		private static bool StartsWith(byte[] encryptedData, byte[] magic)
		{
			return encryptedData is not null
				&& encryptedData.Length >= MAGIC_SIZE
				&& encryptedData.AsSpan(0, MAGIC_SIZE).SequenceEqual(magic);
		}

		private static bool IsValidKeyId(string keyId)
		{
			return !String.IsNullOrEmpty(keyId)
				&& keyId.Length <= KEY_ID_MAX_LENGTH
				&& keyId.All(character => (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9'));
		}

		private static bool IsValidPurpose(string purpose)
		{
			return !String.IsNullOrEmpty(purpose)
				&& purpose.Length <= PURPOSE_MAX_LENGTH
				&& purpose.All(character => (character >= 'a' && character <= 'z') || (character >= '0' && character <= '9') || character == '.' || character == '_' || character == '-');
		}

		private static byte[] DecodeKey(AesGcmKey key)
		{
			byte[] bytes;
			try
			{
				bytes = Convert.FromBase64String(key.Key ?? String.Empty);
			}
			catch (FormatException)
			{
				throw new ArgumentException($"The key '{key.Id}' is not valid base64.");
			}

			if (bytes.Length != KEY_SIZE)
			{
				throw new ArgumentException($"The key '{key.Id}' has {bytes.Length * 8} bits instead of {KEY_SIZE * 8}.");
			}

			return bytes;
		}
	}
}
#endif