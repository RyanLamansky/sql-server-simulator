# Encryption keys

A database's master key, certificates, asymmetric keys and symmetric keys, the statements that create, alter, open and drop them, and the functions that encrypt, decrypt and sign with them.
Statements in `Simulation/Simulation.EncryptionKeys.cs`, the store in `Schemas/EncryptionKeys.cs` (`Database.EncryptionKeys`), the functions in `Parser/Expressions/CryptographicFunctions.cs`, the catalog rows in `BuiltInResources.EncryptionKeys.cs`.
Every behavior below was probed 2026-10-15 against SQL Server 2025; the error matrix and catalog rows were diffed line for line against real through the TDS endpoint.

## What a key is here

The store keeps each key's **material in the clear** on the key, and each `sys.key_encryptions` row's `crypt_property` is random bytes of the length real's encrypted form has.
What a protector does is modeled as a check rather than as cryptography: opening a key by a password compares the password, opening it by a certificate or asymmetric key checks that key pair's private key is reachable and that the key lists it.
Nothing outside the simulator reads the encrypted form, and that is what lets the master key's own material go unmodeled.

The store's entries are immutable, and `ALTER` replaces one under the same id, GUID and material.
A statement's undo puts back the one entry it changed, so key DDL rolls back with its transaction as real's does, and what other sessions did meanwhile stays; what waits for what is in [`locking.md`](locking.md#security-changes-across-transactions).
A session's open keys live on the connection by id (`SimulatedDbConnection.OpenSymmetricKeys`), and those survive a rollback: `OPEN` and `CLOSE` aren't transactional on real.
A backup carries the whole store (`DatabaseImage.Keys.cs`), each key pair with its RSA key — made then, the database keeping it, if no operation has made it yet — so data either side encrypts, before the backup or after it, decrypts on the other.

## Symmetric keys and real's cipher text

SQL Server 2025 parses only `AES_128`, `AES_192` and `AES_256`; `DES`, `TRIPLE_DES`, `RC4` and the rest are Msg 102 near the name.
A key needs an `ENCRYPTION BY` clause, and a protector named twice encrypts it twice.

- **`KEY_SOURCE`** makes the key the first 16, 24 or 32 bytes of the SHA-512 of the source's UTF-16LE form.
- **`IDENTITY_VALUE`** makes its GUID the MD5 of the value's UTF-16LE form with the first byte cleared; without one the GUID is random, with the first byte cleared too, as every key GUID real hands out is.

So a key created from the same pair as a real key decrypts real's cipher text, and real decrypts the simulator's: `ENCRYPTBYKEY` writes the key GUID (`bytes_le` order) followed by the version-2 envelope `ENCRYPTBYPASSPHRASE` uses (`PassPhraseCipher`), under the key's material instead of a passphrase's SHA-256.
The 8000-byte ceiling counts the GUID, so the data limit is 7,943 bytes without an authenticator.

`ENCRYPTBYKEY` uses a key only while the session has it open, and `DECRYPTBYKEY` finds the key by the GUID at the head of the cipher text among the session's open keys, in whichever database they were opened; both answer NULL otherwise.
`sys.openkeys` lists the session's open keys in every database, read from any of them, and a key dropped since it was opened isn't there.

**`DECRYPTBYKEYAUTOCERT`** and **`DECRYPTBYKEYAUTOASYMKEY`** open the key for the rest of the statement, and any later call in that statement decrypts with it whatever certificate and password that call names — `DECRYPTBYKEY` in the same statement still sees it closed, and the next statement starts without it.
That cache is `StatementContext.AutoOpenedKeys`.

## The master key

`CREATE MASTER KEY` needs `ENCRYPTION BY PASSWORD` (Msg 33161 while the batch compiles), and the key starts protected by the service master key too.
While the service master key protects it, every session can use it; drop that encryption and a session must `OPEN MASTER KEY` first, which is what creating a certificate without a password and using a certificate's private key need (Msg 15581: state 1 without a master key, 7 with one the session can't use).
`ALTER MASTER KEY` checks the password policy before availability, and a master key keeps at least one password.
`REGENERATE` gives a new GUID and leaves the one new password.

Passwords meet the login policy's rules without a login name to exclude: eight characters (Msg 33062), then three of four character sets (Msg 33064).

## Certificates and asymmetric keys

Both are a `KeyPair`: an RSA key generated when an operation first needs it — reading `sys.asymmetric_keys.public_key` is one — so a database full of them costs nothing until one is used, whose private half the master key or a password protects.
Every certificate is self-signed over a 3072-bit key; an asymmetric key is `RSA_2048`, `RSA_3072` or `RSA_4096`, SQL Server 2025 parsing nothing shorter, and its `public_key` is the CryptoAPI `PUBLICKEYBLOB` real writes.
A certificate's thumbprint is 20 bytes under an `S-1-9-1` SID, an asymmetric key's 8 under `S-1-9-2`.
`START_DATE` and `EXPIRY_DATE` keep whole seconds, the start defaulting to now and the expiry to a year after the start; one created already expired or not yet valid is created with Msg 15214 / 15215.

**The subject is read as an X.500 name after `CN=`** (`CertificateSubject`), which is why real shows some subjects oddly: `'O=Bar, CN=Foo'` is two attributes and shows as `"""O=Bar"", Foo"`, `'a=b'` as `"""a=b"""`, leading and trailing spaces are dropped, and a component that isn't `type=value` — `'a,b'`, `'a+b'`, a stray quote — is Msg 15297 state 46.
The rule was inferred from real's output, not from documentation: each attribute value is quoted where it holds a special character, the values join with `", "`, and the result is quoted again by the same rule.

The `…BYCERT` and `…BYASYMKEY` functions use RSA-OAEP with SHA-256, so the data limit is the key's byte length less 66 — 318 bytes for a certificate — and real's output is the cipher text in CryptoAPI's little-endian order followed by `0x00010001`.
`SIGNBY…` writes the eight bytes `0x0100070204000000` and a deterministic signature.
They answer NULL rather than raise where `OPEN SYMMETRIC KEY` raises: a removed private key, a password-protected one without its password, a master-key-protected one with a password, or a master key the session can't use.
`OPEN SYMMETRIC KEY` checks a certificate's private key before asking whether the key lists the certificate, and an asymmetric key's after.
`ASYMKEYPROPERTY` answers `sid` and `string_sid` alone: `algorithm_desc`, which real documents, is NULL there for every key a database creates.

`ALTER CERTIFICATE` / `ALTER ASYMMETRIC KEY … WITH PRIVATE KEY` re-protect the private key, by a new password or — given only the old one — by the master key; `REMOVE PRIVATE KEY` leaves the public half, which still encrypts and verifies.
A certificate's private key can't be removed while a key is encrypted by the certificate (Msg 33011), but an asymmetric key's can, and opening that key by it is Msg 15556 afterwards.
The two classes word several refusals differently, each its own factory: a decryption password for a master-key protection is Msg 15397 for a certificate and Msg 15147 for an asymmetric key, and re-protecting a private key that isn't there Msg 15342 and Msg 15563.

## Permissions and ownership

A principal sees a key or certificate — its catalog row, its name through `KEY_ID` / `CERT_ID`, opening it — as its owner, with full metadata visibility, or holding any permission on it (`PermissionChecker.CanViewKeyMetadata`), granted on the `SYMMETRIC KEY::` / `CERTIFICATE::` / `ASYMMETRIC KEY::` classes or reaching them through the permission graph ([`permissions.md`](permissions.md) has the class rules).
Creating a certificate takes `CREATE CERTIFICATE`, an asymmetric key `CREATE ASYMMETRIC KEY` and a symmetric key `ALTER ANY SYMMETRIC KEY` (Msg 15247 without), the master key's DDL `CONTROL` on the database, and a principal that can't see a key gets the same Msg 15151 as for a key that doesn't exist.

`ALTER AUTHORIZATION` moves a symmetric key to a user or a role but a certificate or asymmetric key to a user only (Msg 15345), and drops the permissions granted on it, as a drop does.
Each key statement raises its DDL event — `CREATE_MASTER_KEY` through `DROP_SYMMETRIC_KEY`, the master key's with no object or owner — whose `CommandText` runs through the statement's `;` and shows every password as `'******'`, while a `KEY_SOURCE` or `IDENTITY_VALUE` shows as written.

## Divergences

- **A certificate is no X.509 certificate**: its thumbprint and serial number are random — as is an asymmetric key's thumbprint — and every RSA key is the simulator's own, so cipher text and signatures round-trip within the simulator but not against real.
  `CERTENCODED` / `CERTPRIVATEKEY` of a certificate that exists raise `NotSupportedException` for that reason.
- **`sys.key_encryptions.crypt_property`** is random bytes of real's length, not an encryption of the key.
- **The DONE token** a key statement sends over TDS follows its leading keyword (`OPEN` and `CLOSE` close as the cursor statements do); real's was not captured.

## Not modeled yet

- `CREATE CERTIFICATE` / `CREATE ASYMMETRIC KEY … FROM` a file, binary, assembly or provider, loading a private key from one, `BACKUP CERTIFICATE`, `BACKUP` / `RESTORE MASTER KEY`, SQL Server 2025's `BACKUP` / `RESTORE SYMMETRIC KEY`, and the service master key's statements.
- Temporary symmetric keys (`#name`) and keys from an extensible key management provider.
- Module signing (`ADD SIGNATURE`, `IS_OBJECTSIGNED`, `sys.crypt_properties`), and users and logins mapped to a certificate.
- Real's `master` holds the `##MS_…##` system certificates, which `CERT_ID` finds there; here `master` starts with none.
