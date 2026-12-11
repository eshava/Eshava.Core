using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Eshava.Core.Security.Cryptography;
using Eshava.Core.Security.Cryptography.Constants;
using Eshava.Core.Security.Cryptography.Interfaces;
using Eshava.Core.Security.Cryptography.Models;
using FluentAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Eshava.Test.Core.Security.Cryptography
{
	[TestClass, TestCategory("Core.Security")]
	public class AesGcmEngineBoundTest
	{
		private const string INPUT = "Darkwing Duck knows QuackFu";
		private const string KEY_ID = "k202610";
		private const string PURPOSE = "servicehook.secret";

		private AesGcmEngine _classUnderTest;
		private Guid _recordId;

		[TestInitialize]
		public void Setup()
		{
			_classUnderTest = new AesGcmEngine(CreateSettings(KEY_ID, (KEY_ID, CreateKey())));
			_recordId = Guid.NewGuid();
		}

		[TestMethod]
		public void TypeIsAesGcmTest()
		{
			// Act & Assert
			((IBoundSymmetricCryptographyEngine)_classUnderTest).Type.Should().Be(SymmetricCryptographyEngineConstants.AESGCM);
		}

		[TestMethod]
		public void EncryptAndDecryptTest()
		{
			// Act
			var encrypted = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);
			var decrypted = _classUnderTest.Decrypt(encrypted, PURPOSE, _recordId);

			// Assert
			decrypted.Should().Be(INPUT);
			Convert.ToBase64String(encrypted).Should().StartWith("ESB1");
			encrypted.Length.Should().Be(3 + 1 + KEY_ID.Length + 12 + Encoding.Unicode.GetByteCount(INPUT) + 16);
			Encoding.ASCII.GetString(encrypted, 4, KEY_ID.Length).Should().Be(KEY_ID);
			AesGcmEngine.IsBoundAesGcmFormat(encrypted).Should().BeTrue();
			AesGcmEngine.IsAesGcmFormat(encrypted).Should().BeFalse();
		}

		[TestMethod]
		public void PurposeAndRecordIdAreNotStoredTest()
		{
			// Act
			var encrypted = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);

			// Assert
			encrypted.AsSpan().IndexOf(Encoding.ASCII.GetBytes(PURPOSE)).Should().Be(-1);
			encrypted.AsSpan().IndexOf(_recordId.ToByteArray(bigEndian: true)).Should().Be(-1);
		}

		[TestMethod]
		public void EncryptTwiceGivesDifferentValuesTest()
		{
			// Act
			var first = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);
			var second = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);

			// Assert
			var headerLength = 4 + KEY_ID.Length;
			first.AsSpan(0, headerLength).SequenceEqual(second.AsSpan(0, headerLength)).Should().BeTrue();
			first.AsSpan(headerLength).SequenceEqual(second.AsSpan(headerLength)).Should().BeFalse();
		}

		[TestMethod]
		[DataRow("servicehook.authheader")]
		[DataRow("servicehook.secre")]
		[DataRow("servicehook.secrets")]
		public void DecryptForAnotherPurposeThrowsTest(string otherPurpose)
		{
			// Arrange
			var encrypted = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);

			// Act
			var act = () => _classUnderTest.Decrypt(encrypted, otherPurpose, _recordId);

			// Assert
			act.Should().Throw<CryptographicException>();
		}

		[TestMethod]
		public void DecryptForAnotherRecordThrowsTest()
		{
			// Arrange
			var encrypted = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);

			// Act
			var act = () => _classUnderTest.Decrypt(encrypted, PURPOSE, Guid.NewGuid());

			// Assert
			act.Should().Throw<CryptographicException>();
		}

		[TestMethod]
		public void BoundValueIsRefusedUnboundTest()
		{
			// Arrange
			var encrypted = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);

			// Act
			var act = () => _classUnderTest.Decrypt(encrypted);

			// Assert
			act.Should().Throw<CryptographicException>();
		}

		[TestMethod]
		public void UnboundValueIsRefusedBoundTest()
		{
			// Arrange
			var encrypted = _classUnderTest.Encrypt(INPUT);

			// Act
			var act = () => _classUnderTest.Decrypt(encrypted, PURPOSE, _recordId);

			// Assert
			act.Should().Throw<CryptographicException>();
		}

		[TestMethod]
		public void UnboundValueWithBoundMagicIsRefusedTest()
		{
			// Arrange
			var encrypted = _classUnderTest.Encrypt(INPUT);
			encrypted[1] = 0x20;
			encrypted[2] = 0x75;

			// Act
			var act = () => _classUnderTest.Decrypt(encrypted, PURPOSE, _recordId);

			// Assert
			AesGcmEngine.IsBoundAesGcmFormat(encrypted).Should().BeTrue();
			act.Should().Throw<CryptographicException>();
		}

		[TestMethod]
		public void DecryptRejectsEveryFlippedBitTest()
		{
			// Arrange
			var encrypted = _classUnderTest.Encrypt(INPUT, PURPOSE, _recordId);
			var rejected = 0;

			// Act
			for (var index = 0; index < encrypted.Length * 8; index++)
			{
				var tampered = (byte[])encrypted.Clone();
				tampered[index / 8] ^= (byte)(1 << (index % 8));

				try
				{
					_classUnderTest.Decrypt(tampered, PURPOSE, _recordId);
				}
				catch (CryptographicException)
				{
					rejected++;
				}
			}

			// Assert
			rejected.Should().Be(encrypted.Length * 8);
		}

		[TestMethod]
		public void DecryptWithOlderKeyAfterRotationTest()
		{
			// Arrange
			var oldKey = CreateKey();
			var oldEngine = new AesGcmEngine(CreateSettings("k202610", ("k202610", oldKey)));
			var rotatedEngine = new AesGcmEngine(CreateSettings("k202710", ("k202610", oldKey), ("k202710", CreateKey())));

			// Act
			var encryptedWithOldKey = oldEngine.Encrypt(INPUT, PURPOSE, _recordId);

			// Assert
			rotatedEngine.Decrypt(encryptedWithOldKey, PURPOSE, _recordId).Should().Be(INPUT);
		}

		[TestMethod]
		public void EncryptWithoutActiveKeyIdThrowsTest()
		{
			// Arrange
			var engine = new AesGcmEngine(CreateSettings(null, (KEY_ID, CreateKey())));

			// Act
			var act = () => engine.Encrypt(INPUT, PURPOSE, _recordId);

			// Assert
			act.Should().Throw<InvalidOperationException>();
		}

		[TestMethod]
		public void PurposeOfHundredCharactersIsAcceptedTest()
		{
			// Arrange
			var purpose = new string('a', 98) + "_-";

			// Act
			var encrypted = _classUnderTest.Encrypt(INPUT, purpose, _recordId);

			// Assert
			_classUnderTest.Decrypt(encrypted, purpose, _recordId).Should().Be(INPUT);
		}

		[TestMethod]
		[DataRow(null)]
		[DataRow("")]
		[DataRow("ServiceHook.Secret")]
		[DataRow("servicehook secret")]
		[DataRow("servicehook.schlüssel")]
		[DataRow("servicehook/secret")]
		public void InvalidPurposeThrowsTest(string purpose)
		{
			// Act
			var encrypt = () => _classUnderTest.Encrypt(INPUT, purpose, _recordId);
			var decrypt = () => _classUnderTest.Decrypt(new byte[64], purpose, _recordId);

			// Assert
			encrypt.Should().Throw<ArgumentException>();
			decrypt.Should().Throw<ArgumentException>();
		}

		[TestMethod]
		public void PurposeOfHundredAndOneCharactersThrowsTest()
		{
			// Act
			var act = () => _classUnderTest.Encrypt(INPUT, new string('a', 101), _recordId);

			// Assert
			act.Should().Throw<ArgumentException>();
		}

		[TestMethod]
		public void EmptyRecordIdThrowsTest()
		{
			// Act
			var encrypt = () => _classUnderTest.Encrypt(INPUT, PURPOSE, Guid.Empty);
			var decrypt = () => _classUnderTest.Decrypt(new byte[64], PURPOSE, Guid.Empty);

			// Assert
			encrypt.Should().Throw<ArgumentException>();
			decrypt.Should().Throw<ArgumentException>();
		}

		private static string CreateKey()
		{
			return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
		}

		private static AesGcmSettings CreateSettings(string activeKeyId, params (string Id, string Key)[] keys)
		{
			var settings = new AesGcmSettings
			{
				ActiveKeyId = activeKeyId,
				Keys = new List<AesGcmKey>()
			};

			foreach (var key in keys)
			{
				settings.Keys.Add(new AesGcmKey { Id = key.Id, Key = key.Key });
			}

			return settings;
		}
	}
}