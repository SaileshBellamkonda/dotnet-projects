# Known-hosts and authorized-keys file formats

The file formats of the built-in key stores. The JSON formats are our own design: the files of other products are not
used as a model. The one file of another format that is read is the [text `authorized_keys` file](#text-authorized-keys)
of a home folder. The requirements are KEY-62, KEY-64 and KEY-65 of
[the key requirements](spec/keys.md), and the cases are in [the key cases](test-cases/keys-00001.md). Private keys and
public key files have standard formats (PKCS#8 and RFC 4716) and are not covered here.

A consumer can replace either store through `ISshKnownHostStore` or `ISshAuthorizedKeyStore` and keep the data in any
form.

## File layout

- UTF-8 text without a byte order mark. Each line ends with LF; CR LF is read too, and the last line end may be
  missing.
- Every line is one JSON object, in which each member name appears once. There are no blank lines, comments or
  continuation lines.
- The first line is the header: `format` names the kind of store and `version` is a number, at present 1.
- Each further line is one entry.
- A line has at most 65536 bytes without its line end.

A reader rejects the whole file when the header is missing or names another format, when the version is higher than it
knows, or when a line is too long, is not a JSON object, lacks a required member, holds a member this page does not
name or has a value outside its range. The failure names the line number. Nothing is skipped, because a skipped line
could be a revocation.

## Reading

The built-in stores take `SshKeyStoreOptions`.

- A file over `MaximumFileSize` (16 MiB by default) is refused, and so is a change that would make one.
- On Unix a file that its group or others can write is refused with `SshKeyFailure.UnsafePermissions`.
  `CheckPermissions` turns this off, for a mounted file system that cannot express the modes. Only the file is checked,
  not its owner and not its folder. On Windows nothing is checked.
- A key of a type in `KeyTypes` (RSA and ECDSA by default) must be valid, as in a public key file; an entry with a
  damaged key fails the whole file, because a damaged revocation would refuse nothing.
- A file that cannot be read or written fails with `SshKeyException`, which holds the cause as its inner exception.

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

An entry of a key type that is not in `KeyTypes` is kept and returned, so a revocation is never lost.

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
| `expires` | no | An RFC 3339 date and time in UTC written with `Z`, after which the key no longer authenticates. A login with such a key is refused the public key subsystem |
| `options` | no | The attributes of the public key subsystem (RFC 4819 section 4.1), each with `name`, `value` and `critical` |

A lookup returns the entries of one user only. It leaves out an entry whose `expires` has come, as `TimeProvider` of the
options tells the time. The entry stays in the file until it is removed.

An option is a restriction, so a lookup never returns a key without one of its restrictions. An entry with a critical
option whose name is not an attribute of RFC 4819 section 4.1 is left out of the lookup: the store cannot tell that it
would be enforced. The entry stays in the file, and adding one is refused. A server that enforces attributes of its own
needs a store of its own.

## Home folder keys

`SshHomeAuthorizedKeysStore` reads two files below a user's home folder. The caller says where that folder is.

| File | Format | Changed by the store |
|---|---|---|
| `.goldbull-ssh/authorized_keys.json` | [Authorized keys](#authorized-keys) | add, change, remove |
| `.ssh/authorized_keys` | [Text authorized keys](#text-authorized-keys) | remove only |

- A lookup returns the keys of both files. For a key that is in both, the JSON entry alone counts, with its restrictions
  and expiry. An entry that has expired, or that the lookup leaves out, does not fall back to the text line.
- Either file has at most 1 MiB; `MaximumFileSize` of the options can lower that limit and not raise it.
- Either file may be absent. A file that is there and cannot be used (too large, refused, or JSON that does not parse)
  fails the lookup, so that no key of either file is used.
- `authorized_keys2` is not read.
- A removal takes every line that holds the key out of the text file, whatever its options are, and leaves every other
  byte as it was. The text file is written first, so that a removal that stops part way never leaves the key with fewer
  restrictions.
- The files are reached through `ISshKeyFileAccess`. The built-in `SshKeyFileAccess` refuses a file or lock file that is
  a symbolic link and, on Unix, one that its group or others can write. On Linux it also refuses, without waiting,
  anything that is not a regular file. On Windows and on another Unix a link that is put in place between the look and
  the open is followed. It does not check the owner of a file or the folders above it, links among them included; a
  server that reads the files of its users supplies an access of its own.
- Other programs do not take the lock of the store, so a change that such a program makes to the text file while the
  store removes a key can be lost.

## Text authorized keys

The line format has no specification. It is taken from the published
[sshd manual page](https://manpages.debian.org/bookworm/openssh-server/sshd.8.en.html), section
"AUTHORIZED_KEYS FILE FORMAT", and from no other source.

A line holds optional options, the key type, the key in base64 and an optional comment, separated by spaces. Empty lines
and lines that start with `#` are skipped. A line has at most 8192 bytes. A key of a type that is not in `KeyTypes` skips
the line. Options are separated by commas; a value is in double quotes, where `\"` stands for a quote. Names are read
whatever their case.

An option that is unknown, unsupported or not well formed rejects the whole line, and so does a repeated option other
than the two permit options.

| Option | Treatment |
|---|---|
| `command="..."` | The command runs in place of what the client asks for, and subsystems, SFTP included, are refused. The program gets what the client asked to run in `SSH_ORIGINAL_COMMAND` |
| `from="..."` | Literal addresses and `address/length` only. A host name, a wildcard or a negation rejects the line |
| `expiry-time="..."` | `YYYYMMDD`, `YYYYMMDDHHMM` or `YYYYMMDDHHMMSS`, in UTC with `Z`, else in the local time zone |
| `no-pty`, `no-agent-forwarding`, `no-port-forwarding`, `no-X11-forwarding` | The matching restriction |
| `restrict` | All four restrictions above |
| `pty`, `agent-forwarding`, `port-forwarding`, `X11-forwarding` | Lift what `restrict` set; an explicit `no-` option wins |
| `permitopen="host:port"` | A forwarding connects to the listed pairs only. Exact hosts and ports; an IPv6 address is in square brackets |
| `permitlisten="[host:]port"` | The server listens on the listed places only. Without a host, on any address |
| `no-user-rc`, `user-rc` | Accepted, without effect: the server runs no such file |
| `environment=`, `cert-authority`, `principals=`, `tunnel=`, `no-touch-required`, `verify-required` | Not supported: the line is rejected |

A comment that is not empty becomes the `comment` attribute. The pairs of the permit options become the private
attributes `permit-open@gold-bull.in` and `permit-listen@gold-bull.in`, which the server applies and a consumer's own
handler of a forwarding is refused by. The JSON store does not take them.

## Writing

- A store file that does not exist holds no entries. The first change creates it, in a folder that exists.
- A new file is readable and writable by its owner only, and so is a file that replaces it.
- A change keeps the text of the lines it does not touch.
- An entry whose line would pass the line limit is refused, and so is one whose key is damaged.
- A writer takes an exclusive lock on a file next to the store (the store's path with `.lock` appended), writes the
  complete new content to a temporary file in the same folder and renames it over the store. A reader therefore always
  sees a complete file, and two writers do not lose each other's entries. A writer or reader waits up to 30 seconds for
  another holder of the file; any other failure is reported at once.
- A store that cannot be read is never rewritten.
