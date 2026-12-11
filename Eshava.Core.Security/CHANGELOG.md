# Changelog

Notable changes per released version of `Eshava.Core.Security`, newest first. Versions before 1.0.1
are not documented here — the Git history is the source for those.

## Unreleased

### Added

* **`IBoundSymmetricCryptographyEngine`**: encrypting a value bound to a purpose and a record id, both
  authenticated as associated data and not stored, so a value copied into another field or record no longer
  decrypts. Implemented by `AesGcmEngine` and `MigratingCryptographyEngine`.
* **A bound format with a header of its own**, base64 prefix `ESB1`, and `AesGcmEngine.IsBoundAesGcmFormat`.
  The unbound format (`ESG1`) is unchanged; values written before stay readable.

## 1.1.0

### Changed

* **`PasswordAlgorithmEngine` hashes passwords with PBKDF2 and HMAC-SHA256 at 600,000 iterations**, a
  32-byte salt and a 32-byte hash, instead of HMAC-SHA1 at 1,000 iterations with 256 bytes each. The hash
  describes itself: `$pbkdf2-sha256$<iterations>$<base64>`; the salt stays a value of its own. `Verify`
  takes the iteration count from the stored value, so raising it later only changes what `Hash` writes. A
  constructor taking the iteration count sets it for new hashes.
* **Breaking: a hash written by 1.0.2 or earlier no longer verifies.** `Verify` refuses every value without
  a recognised prefix. Stored passwords have to be set anew.
* Hashes are compared in constant time.

### Added

* **`HashSecret` and `VerifySecret`** for long random secrets a system generates, such as client secrets:
  a salted SHA-256, stored as `$sha256$<base64>`, without a work factor — a secret's length is what protects
  it, and it may be checked on every request. A password hash does not verify as a secret, nor the reverse.

## 1.0.2

### Changed

* **`PasswordAlgorithmEngine` names its algorithm and draws its salt without obsolete types.** PBKDF2
  with HMAC-SHA1 and 1,000 iterations, as before, now stated explicitly, and the salt comes from
  `RandomNumberGenerator` instead of `RNGCryptoServiceProvider`. **Every hash is byte for byte the
  same**, so stored hashes keep verifying; the change only removes the warnings SYSLIB0041 and
  SYSLIB0023 that the targets added in 1.0.1 report. Those parameters are weak by today's standards — raising them
  changes every hash and needs a format that tells old hashes from new ones.

## 1.0.1

### Added

* **`AesGcmEngine`, an authenticated symmetric engine.** AES-GCM with a 256-bit key, a random 96-bit
  nonce per value and a 128-bit tag. Every value carries a header — a three-byte magic whose base64 is
  `ESG1`, then the id of the key it was written with — and the header is authenticated together with
  the value. A changed bit, a swapped key id or a truncated value throws instead of decrypting to
  something else. The plaintext is encoded as UTF-16LE, as in `RijndaelEngine`.
* **A key ring, `AesGcmSettings`.** `ActiveKeyId` names the key new values are written with; `Keys`
  holds every key a stored value may name, each a base64 encoded 256-bit key under an id of 1 to 16
  lower-case letters and digits. Rotating a key means adding one and switching `ActiveKeyId`; the
  older values stay readable. Without an active key id the engine decrypts but refuses to encrypt.
* **`MigratingCryptographyEngine`** for moving stored values off `RijndaelEngine`: it decrypts a value
  carrying the header through AES-GCM and anything else through the legacy engine, and encrypts
  through AES-GCM once an active key id is set, through the legacy engine until then.
* **`SymmetricCryptographyEngineConstants`**, the values of `ISymmetricCryptographyEngine.Type` —
  `RIJNDAEL`, `AESGCM`, `MIGRATING` — usable as keys when several engines are registered side by side.
* **Targets `net8.0`, `net9.0` and `net10.0`** beside `netstandard2.0`. The AES-GCM types exist only
  in the `net8.0` builds and above, since `System.Security.Cryptography.AesGcm` is not part of
  .NET Standard 2.0.

### Changed

* **`RijndaelEngine` uses `Aes.Create()` instead of `RijndaelManaged`**, which is obsolete since
  .NET 6. With the 128-bit block size `RijndaelManaged` always used, both are the same algorithm, so
  values written by either are read by the other; the settings and the output format are unchanged.
* **`RijndaelEngine.Type` returns `SymmetricCryptographyEngineConstants.RIJNDAEL`**, which is the
  same string, `"Rijndael"`, as before.

`ISymmetricCryptographyEngine` is unchanged.
