using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Eshava.Core.Security.Hash;
using FluentAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Eshava.Test.Core.Security.Hash
{
	[TestClass, TestCategory("Core.Security")]
	public class PasswordAlgorithmEngineTest
	{
		private const string PASSWORD = "Darkwing Duck";
		private const int LOW_ITERATIONS = 1000;

		private PasswordAlgorithmEngine _classUnderTest;

		[TestInitialize]
		public void Setup()
		{
			_classUnderTest = new PasswordAlgorithmEngine();
		}

		[TestMethod]
		public void HashWritesPbkdf2Sha256With600000IterationsTest()
		{
			// Act
			var result = _classUnderTest.Hash(PASSWORD);

			// Assert
			result.HashBase64.Should().StartWith("$pbkdf2-sha256$600000$");
			Convert.FromBase64String(result.HashBase64.Split('$').Last()).Should().HaveCount(32);
			Convert.FromBase64String(result.SaltBase64).Should().HaveCount(32);
		}

		[TestMethod]
		public void HashIsPbkdf2WithHmacSha256Test()
		{
			// Arrange
			var engine = new PasswordAlgorithmEngine(LOW_ITERATIONS);

			// Act
			var result = engine.Hash(PASSWORD);

			// Assert
			var expected = Rfc2898DeriveBytes.Pbkdf2(PASSWORD, Convert.FromBase64String(result.SaltBase64), LOW_ITERATIONS, HashAlgorithmName.SHA256, 32);
			result.HashBase64.Should().Be("$pbkdf2-sha256$1000$" + Convert.ToBase64String(expected));
		}

		[TestMethod]
		public void HashAndVerifySuccessTest()
		{
			// Act
			var resultHash = _classUnderTest.Hash(PASSWORD);
			var resultVerify = _classUnderTest.Verify(PASSWORD, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeTrue();
		}

		[TestMethod]
		public void HashTwiceGivesDifferentSaltsTest()
		{
			// Arrange
			var engine = new PasswordAlgorithmEngine(LOW_ITERATIONS);

			// Act
			var first = engine.Hash(PASSWORD);
			var second = engine.Hash(PASSWORD);

			// Assert
			first.SaltBase64.Should().NotBe(second.SaltBase64);
			first.HashBase64.Should().NotBe(second.HashBase64);
		}

		[TestMethod]
		public void VerifyReadsTheIterationsFromTheStoredHashTest()
		{
			// Arrange
			var resultHash = new PasswordAlgorithmEngine(LOW_ITERATIONS).Hash(PASSWORD);

			// Act
			var resultVerify = _classUnderTest.Verify(PASSWORD, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeTrue();
		}

		[TestMethod]
		public void VerifyWrongPasswordTest()
		{
			// Arrange
			var engine = new PasswordAlgorithmEngine(LOW_ITERATIONS);
			var resultHash = engine.Hash(PASSWORD);

			// Act
			var resultVerify = engine.Verify("QuackFu", resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifyWrongSaltTest()
		{
			// Arrange
			var engine = new PasswordAlgorithmEngine(LOW_ITERATIONS);
			var resultHash = engine.Hash(PASSWORD);
			var otherSalt = engine.Hash(PASSWORD).SaltBase64;

			// Act
			var resultVerify = engine.Verify(PASSWORD, resultHash.HashBase64, otherSalt);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifyChangedIterationsTest()
		{
			// Arrange
			var engine = new PasswordAlgorithmEngine(LOW_ITERATIONS);
			var resultHash = engine.Hash(PASSWORD);
			var changedHash = resultHash.HashBase64.Replace("$1000$", "$1001$");

			// Act
			var resultVerify = engine.Verify(PASSWORD, changedHash, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifyRefusesTheFormerPbkdf2Sha1HashTest()
		{
			// Arrange: what every version up to 1.0.2 stored - PBKDF2-SHA1, 1,000 iterations, 256 bytes, no prefix
			var salt = RandomNumberGenerator.GetBytes(256);
			var legacyHash = Rfc2898DeriveBytes.Pbkdf2(PASSWORD, salt, 1000, HashAlgorithmName.SHA1, 256);

			// Act
			var resultVerify = _classUnderTest.Verify(PASSWORD, Convert.ToBase64String(legacyHash), Convert.ToBase64String(salt));

			// Assert
			resultVerify.Should().BeFalse();
		}

		[DataTestMethod]
		[DataRow(null)]
		[DataRow("")]
		[DataRow("$pbkdf2-sha256$")]
		[DataRow("$pbkdf2-sha256$1000")]
		[DataRow("$pbkdf2-sha256$abc$AAAA")]
		[DataRow("$pbkdf2-sha256$0$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
		[DataRow("$pbkdf2-sha256$1000$not base64")]
		[DataRow("$pbkdf2-sha256$1000$AAAA")]
		[DataRow("$sha256$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
		public void VerifyRefusesMalformedHashesTest(string hash)
		{
			// Arrange
			var salt = Convert.ToBase64String(new byte[32]);

			// Act
			var resultVerify = _classUnderTest.Verify(PASSWORD, hash, salt);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[DataTestMethod]
		[DataRow(null)]
		[DataRow("")]
		[DataRow("not base64")]
		[DataRow("AAAA")]
		public void VerifyRefusesMalformedSaltsTest(string salt)
		{
			// Arrange
			var resultHash = new PasswordAlgorithmEngine(LOW_ITERATIONS).Hash(PASSWORD);

			// Act
			var resultVerify = _classUnderTest.Verify(PASSWORD, resultHash.HashBase64, salt);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifyNullPasswordTest()
		{
			// Arrange
			var resultHash = new PasswordAlgorithmEngine(LOW_ITERATIONS).Hash(PASSWORD);

			// Act
			var resultVerify = _classUnderTest.Verify(null, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void HashNullPasswordThrowsTest()
		{
			// Act
			Action act = () => _classUnderTest.Hash(null);

			// Assert
			act.Should().Throw<ArgumentNullException>();
		}

		[TestMethod]
		public void ConstructorRefusesZeroIterationsTest()
		{
			// Act
			Action act = () => new PasswordAlgorithmEngine(0);

			// Assert
			act.Should().Throw<ArgumentOutOfRangeException>();
		}

		[TestMethod]
		public void HashSecretWritesSaltedSha256Test()
		{
			// Arrange
			var secret = "Launchpad McQuack";

			// Act
			var result = _classUnderTest.HashSecret(secret);

			// Assert
			var salt = Convert.FromBase64String(result.SaltBase64);
			salt.Should().HaveCount(32);
			var expected = SHA256.HashData(salt.Concat(Encoding.UTF8.GetBytes(secret)).ToArray());
			result.HashBase64.Should().Be("$sha256$" + Convert.ToBase64String(expected));
		}

		[TestMethod]
		public void HashSecretAndVerifySecretSuccessTest()
		{
			// Arrange
			var secret = "Launchpad McQuack";

			// Act
			var resultHash = _classUnderTest.HashSecret(secret);
			var resultVerify = _classUnderTest.VerifySecret(secret, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeTrue();
		}

		[TestMethod]
		public void VerifySecretWrongSecretTest()
		{
			// Arrange
			var resultHash = _classUnderTest.HashSecret("Launchpad McQuack");

			// Act
			var resultVerify = _classUnderTest.VerifySecret("Launchpad McQuacks", resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifySecretWrongSaltTest()
		{
			// Arrange
			var secret = "Launchpad McQuack";
			var resultHash = _classUnderTest.HashSecret(secret);

			// Act
			var resultVerify = _classUnderTest.VerifySecret(secret, resultHash.HashBase64, _classUnderTest.HashSecret(secret).SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifySecretRefusesAPasswordHashTest()
		{
			// Arrange
			var resultHash = new PasswordAlgorithmEngine(LOW_ITERATIONS).Hash(PASSWORD);

			// Act
			var resultVerify = _classUnderTest.VerifySecret(PASSWORD, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifyRefusesASecretHashTest()
		{
			// Arrange
			var resultHash = _classUnderTest.HashSecret(PASSWORD);

			// Act
			var resultVerify = _classUnderTest.Verify(PASSWORD, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifySecretRefusesTheFormerPbkdf2Sha1HashTest()
		{
			// Arrange
			var salt = RandomNumberGenerator.GetBytes(256);
			var legacyHash = Rfc2898DeriveBytes.Pbkdf2(PASSWORD, salt, 1000, HashAlgorithmName.SHA1, 256);

			// Act
			var resultVerify = _classUnderTest.VerifySecret(PASSWORD, Convert.ToBase64String(legacyHash), Convert.ToBase64String(salt));

			// Assert
			resultVerify.Should().BeFalse();
		}

		[DataTestMethod]
		[DataRow(null)]
		[DataRow("")]
		[DataRow("$sha256$")]
		[DataRow("$sha256$not base64")]
		[DataRow("$sha256$AAAA")]
		public void VerifySecretRefusesMalformedHashesTest(string hash)
		{
			// Act
			var resultVerify = _classUnderTest.VerifySecret(PASSWORD, hash, Convert.ToBase64String(new byte[32]));

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void VerifySecretNullSecretTest()
		{
			// Arrange
			var resultHash = _classUnderTest.HashSecret(PASSWORD);

			// Act
			var resultVerify = _classUnderTest.VerifySecret(null, resultHash.HashBase64, resultHash.SaltBase64);

			// Assert
			resultVerify.Should().BeFalse();
		}

		[TestMethod]
		public void HashSecretNullThrowsTest()
		{
			// Act
			Action act = () => _classUnderTest.HashSecret(null);

			// Assert
			act.Should().Throw<ArgumentNullException>();
		}
	}
}