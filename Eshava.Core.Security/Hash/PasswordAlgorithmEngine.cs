using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Eshava.Core.Security.Hash.Interfaces;

namespace Eshava.Core.Security.Hash
{
	public sealed class PasswordAlgorithmEngine : IPasswordAlgorithmEngine
	{
		public const string PBKDF2_SHA256_PREFIX = "$pbkdf2-sha256$";
		public const string SHA256_PREFIX = "$sha256$";
		public const int PBKDF2_ITERATIONS = 600_000;

		private const int SALT_SIZE = 32;
		private const int HASH_SIZE = 32;
		private const int MINIMUM_SALT_SIZE = 16;

		private readonly int _iterations;

		public PasswordAlgorithmEngine() : this(PBKDF2_ITERATIONS)
		{

		}

		/// <summary>
		/// A different work factor for new hashes. <see cref="Verify"/> always reads the work factor from the stored value.
		/// </summary>
		public PasswordAlgorithmEngine(int iterations)
		{
			if (iterations < 1)
			{
				throw new ArgumentOutOfRangeException(nameof(iterations));
			}

			_iterations = iterations;
		}

		public (string HashBase64, string SaltBase64) Hash(string password)
		{
			if (password is null)
			{
				throw new ArgumentNullException(nameof(password));
			}

			var salt = CreateSalt();
			var hash = DerivePbkdf2Sha256(password, salt, _iterations, HASH_SIZE);

			return (PBKDF2_SHA256_PREFIX + _iterations.ToString(CultureInfo.InvariantCulture) + "$" + Convert.ToBase64String(hash), Convert.ToBase64String(salt));
		}

		public bool Verify(string password, string hashBase64, string saltBase64)
		{
			if (password is null || String.IsNullOrEmpty(hashBase64) || !hashBase64.StartsWith(PBKDF2_SHA256_PREFIX, StringComparison.Ordinal))
			{
				return false;
			}

			var parts = hashBase64.Substring(PBKDF2_SHA256_PREFIX.Length).Split('$');
			if (parts.Length != 2
				|| !Int32.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
				|| iterations < 1
				|| !TryFromBase64(parts[1], out var expected)
				|| expected.Length < HASH_SIZE
				|| !TryReadSalt(saltBase64, out var salt))
			{
				return false;
			}

			var actual = DerivePbkdf2Sha256(password, salt, iterations, expected.Length);

			return FixedTimeEquals(actual, expected);
		}

		public (string HashBase64, string SaltBase64) HashSecret(string secret)
		{
			if (secret is null)
			{
				throw new ArgumentNullException(nameof(secret));
			}

			var salt = CreateSalt();
			var hash = ComputeSha256(secret, salt);

			return (SHA256_PREFIX + Convert.ToBase64String(hash), Convert.ToBase64String(salt));
		}

		public bool VerifySecret(string secret, string hashBase64, string saltBase64)
		{
			if (secret is null || String.IsNullOrEmpty(hashBase64) || !hashBase64.StartsWith(SHA256_PREFIX, StringComparison.Ordinal))
			{
				return false;
			}

			if (!TryFromBase64(hashBase64.Substring(SHA256_PREFIX.Length), out var expected)
				|| expected.Length != HASH_SIZE
				|| !TryReadSalt(saltBase64, out var salt))
			{
				return false;
			}

			var actual = ComputeSha256(secret, salt);

			return FixedTimeEquals(actual, expected);
		}

		private static byte[] CreateSalt()
		{
			var salt = new byte[SALT_SIZE];
			using (var randomNumberGenerator = RandomNumberGenerator.Create())
			{
				randomNumberGenerator.GetBytes(salt);
			}

			return salt;
		}

		private static bool TryReadSalt(string saltBase64, out byte[] salt)
		{
			return TryFromBase64(saltBase64, out salt) && salt.Length >= MINIMUM_SALT_SIZE;
		}

		private static bool TryFromBase64(string value, out byte[] bytes)
		{
			bytes = null;
			if (String.IsNullOrEmpty(value))
			{
				return false;
			}

			try
			{
				bytes = Convert.FromBase64String(value);

				return true;
			}
			catch (FormatException)
			{
				return false;
			}
		}

		private static byte[] ComputeSha256(string secret, byte[] salt)
		{
			var secretBytes = Encoding.UTF8.GetBytes(secret);
			var input = new byte[salt.Length + secretBytes.Length];
			Array.Copy(salt, input, salt.Length);
			Array.Copy(secretBytes, 0, input, salt.Length, secretBytes.Length);

			using (var sha256 = SHA256.Create())
			{
				return sha256.ComputeHash(input);
			}
		}

		private static byte[] DerivePbkdf2Sha256(string password, byte[] salt, int iterations, int length)
		{
#if NET8_0_OR_GREATER
			return Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, length);
#else
			// .NET Standard 2.0 has no PBKDF2 with a choice of hash, so RFC 8018 section 5.2 is written out
			using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(password)))
			{
				var result = new byte[length];
				var blockSize = hmac.HashSize / 8;
				var blockCount = (length + blockSize - 1) / blockSize;
				var saltWithIndex = new byte[salt.Length + 4];
				Array.Copy(salt, saltWithIndex, salt.Length);

				for (var block = 1; block <= blockCount; block++)
				{
					saltWithIndex[salt.Length] = (byte)(block >> 24);
					saltWithIndex[salt.Length + 1] = (byte)(block >> 16);
					saltWithIndex[salt.Length + 2] = (byte)(block >> 8);
					saltWithIndex[salt.Length + 3] = (byte)block;

					var u = hmac.ComputeHash(saltWithIndex);
					var t = (byte[])u.Clone();
					for (var iteration = 1; iteration < iterations; iteration++)
					{
						u = hmac.ComputeHash(u);
						for (var index = 0; index < t.Length; index++)
						{
							t[index] ^= u[index];
						}
					}

					var offset = (block - 1) * blockSize;
					Array.Copy(t, 0, result, offset, Math.Min(blockSize, length - offset));
				}

				return result;
			}
#endif
		}

		private static bool FixedTimeEquals(byte[] left, byte[] right)
		{
#if NET8_0_OR_GREATER
			return CryptographicOperations.FixedTimeEquals(left, right);
#else
			if (left.Length != right.Length)
			{
				return false;
			}

			var difference = 0;
			for (var index = 0; index < left.Length; index++)
			{
				difference |= left[index] ^ right[index];
			}

			return difference == 0;
#endif
		}
	}
}