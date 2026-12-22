# Known-hosts and authorized-keys file formats

The file formats of the built-in key stores. They are our own design: the files of other products are not read, and
their formats are not used as a model. The requirements are KEY-62, KEY-64 and KEY-65 of
[the key requirements](spec/keys.md), and the cases are in [the key cases](test-cases/keys-00001.md). Private keys and
public key files have standard formats (PKCS#8 and RFC 4716) and are not covered here.

A consumer can replace either store through `ISshKnownHostStore` or `ISshAuthorizedKeyStore` and keep the data in any
form.

## File layout

- UTF-8 text. Each line ends with LF; CR LF is read too.
- Every line is one JSON object. There are no blank lines, comments or continuation lines.
- The first line is the header: `format` names the kind of store and `version` is a number, at present 1.
- Each further line is one entry.
- A line has at most 65536 bytes without its line end.

A reader rejects the whole file when the header is missing or names another format, when the version is higher than it
knows, or when a line is too long, is not a JSON object, lacks a required member, holds a member this page does not
name or has a value outside its range. The failure names the line number. Nothing is skipped, because a skipped line
could be a revocation.

## Known hosts

```json
{"format":"goldbull.known-hosts","version":1}
{"kind":"trusted","host":"server.example","port":22,"key":"<base64>"}
{"kind":"certificate-authority","host":"server.example","port":22,"key":"<base64>"}
{"kind":"revoked","host":"server.example","port":2222,"key":"<base64>"}
```

| Member | Required | Value |
|---|---|---|
| `kind` | yes | `trusted`, `certificate-authority` or `revoked` |
| `host` | yes | The name the client connects to. It is compared without regard to case; there are no patterns |
| `port` | yes | 1 to 65535 |
| `key` | yes | The public key blob of RFC 4253 section 6.6 in base64. The blob itself names the key type |

An entry of a key type that is not registered is kept and returned, so a revocation is never lost.

## Authorized keys

```json
{"format":"goldbull.authorized-keys","version":1}
{"user":"ada","key":"<base64>"}
{"user":"ada","key":"<base64>","owner":"Ada","expires":"2027-01-31T00:00:00Z","options":[{"name":"from","value":"192.0.2.0/24","critical":true}]}
```

| Member | Required | Value |
|---|---|---|
| `user` | yes | The user name, compared exactly |
| `key` | yes | The public key blob in base64 |
| `owner` | no | Who holds the key |
| `expires` | no | An RFC 3339 date and time in UTC, after which the key no longer authenticates |
| `options` | no | The attributes of the public key subsystem (RFC 4819 section 4.1), each with `name`, `value` and `critical` |

A lookup returns the entries of one user only.

## Writing

- A new file is readable and writable by its owner only.
- A writer takes an exclusive lock on a file next to the store (the store's path with `.lock` appended), writes the
  complete new content to a temporary file in the same folder and renames it over the store. A reader therefore always
  sees a complete file, and two writers do not lose each other's entries.
- A store that cannot be read is never rewritten.
