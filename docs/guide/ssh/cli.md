# SSH command-line tool

The application in `src/apps/Cli/Ssh` generates keys, records host keys, transfers files and runs a server. It is not
published as a package or tool; run it from the repository:

```bash
dotnet run --project src/apps/Cli/Ssh -- <command> [options]
```

It is set up to publish as native AOT for linux-x64 and win-x64.

```text
keygen --out FILE [--type ecdsa|rsa] [--bits N] [--overwrite] [--unencrypted]
add-host HOST[:PORT] --fingerprint SHA256:... --known-hosts FILE
sftp get USER@HOST[:PORT] REMOTE LOCAL [--recursive] [--overwrite]
sftp put USER@HOST[:PORT] LOCAL REMOTE [--overwrite]
sftp ls USER@HOST[:PORT] REMOTE
    each sftp command: --known-hosts FILE [--identity FILE]
serve --config FILE [--accept-weak]
    every command: [--verbose]
```

Passphrases and passwords are asked for without being shown, or read as a line from standard input when it is redirected.
The default port is 22. An IPv6 address with a port is written `[::1]:2222`.

| Exit code | Meaning |
|---|---|
| 0 | success |
| 1 | the operation failed |
| 2 | wrong usage or a refused configuration |
| 3 | no connection, or the host key is not the expected one |
| 4 | authentication failed |

## keygen

Writes a private key and `FILE.pub`, and prints the SHA-256 fingerprint. The default type is ECDSA on nistp256;
`--bits` takes 256, 384 or 521 for ECDSA, and 2048 to 16384 in steps of 8 for RSA. A passphrase is asked twice at a
terminal. An empty one is refused unless `--unencrypted` is given. Existing files are kept unless `--overwrite` is given.

## add-host

Connects without logging in, compares the server's key with `--fingerprint` and stores it only when they are equal. Get
the fingerprint from the server's owner by another way. A revoked key is refused, and an earlier trusted key of the same
type for the host is replaced. The file is in the [known-hosts format of the libraries](identity.md#key-files).

## sftp

The host key has to be recorded already. `--identity` logs in with a private key file; without it a password is asked
for. A key file that its group or others can read or write is refused (on Unix). `get` and `put` do not replace what is there without
`--overwrite`, and a file is written under a temporary name and renamed when it is whole. `--recursive` downloads a
folder; it is refused when the folder lists a name that cannot be used here. There is no recursive upload.

## serve

```json
{
  "listen": ["127.0.0.1"],
  "port": 2222,
  "hostKeys": ["host_key"],
  "users": [
    {
      "name": "deploy",
      "authorizedKeys": "authorized_keys",
      "sftpRoot": "files",
      "shell": false,
      "exec": true,
      "forwarding": false
    }
  ]
}
```

| Setting | Default | Meaning |
|---|---|---|
| `listen` | the loopback addresses | IP addresses to listen on |
| `port` | 2222 | 0 takes a free port; the listening addresses are printed |
| `hostKeys` | required | private key files of the server |
| `users` | empty | the users who can log in; a user gets only what is set |
| `legacyAlgorithms` | `false` | offers the legacy algorithms (weak) |
| `allowPrivilegedShell` | `false` | lets a root or elevated server start programs |

A user has `name`, `authorizedKeys`, `noAuthentication`, `sftpRoot`, `shell`, `exec` and `forwarding`. Login is by public
key. `forwarding` allows connections through the server to any target, and remote listening on loopback only. Relative
paths are relative to the folder of the configuration file, comments are allowed, and an unknown or repeated property is
refused. Root and administrators cannot log in.

`serve` does not start when:

- `legacyAlgorithms` or a `noAuthentication` user is set and `--accept-weak` is not given.
- The process is root or elevated, a user has `shell` or `exec`, and `allowPrivilegedShell` is not set.
- The configuration file, a host key or an authorized keys file cannot be read or used, or, on Unix, the configuration
  can be written by its group or others, or a host key can be read or written by them.
- `listen`, `port` or `hostKeys` is invalid, a user has no name or one is given twice, a user has neither
  `authorizedKeys` nor `noAuthentication`, or a named file or folder does not exist.
- An `sftpRoot` holds the configuration, a host key or an authorized keys file: a user could then take the identity of
  the server or let in whom they like. Give SFTP a folder of its own.

Stopping it waits 5 seconds for connections to end. ⚠️ The Windows side of `serve` has not run on Windows.
