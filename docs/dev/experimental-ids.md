# Experimental diagnostic ids

The diagnostic ids of the experimental features of the SSH libraries (`src/ssh/`). A consumer that uses a marked feature
gets its id as a compile error until the consumer suppresses that id.

## Rules

- A feature built from an IETF draft carries `System.Diagnostics.CodeAnalysis.ExperimentalAttribute`: on the assembly
  when the whole project is experimental, otherwise on each type or member. Features built from an RFC and our own
  designs are not marked.
- An id is `GBSSH` and three digits. Each feature has one id, and a feature spread over several packages shares it. An id
  is never reused.
- The attribute takes the id and a `UrlFormat` that points to the guide page of the feature, both as string literals.
- A project of this repository that uses a marked API suppresses that id only, at the narrowest scope, with a comment.
- The change that adds a mark adds its row here. The architecture tests check the marks against this table.

## Ids

| Id | Feature | Projects |
|---|---|---|
| GBSSH001 | SFTP | `Ssh.Sftp.Abstractions`, `Ssh.Sftp.Protocol`, `Ssh.Sftp.Client`, `Ssh.Sftp.Server` |
| GBSSH002 | Strict key exchange | `Ssh.Protocol` |
| GBSSH003 | Delayed compression | `Ssh.Protocol` |
| GBSSH004 | AES-GCM draft names | `Ssh.Protocol` |
| GBSSH005 | Certificates | `Ssh.Certificates` |
| GBSSH006 | Signature files | `Ssh.Signatures` |
| GBSSH007 | Host key rotation | `Ssh.HostKeys.Rotation`, `Ssh.Abstractions` |
| GBSSH008 | KEM authentication | `Ssh.Authentication.Kem`, `Ssh.Authentication.Kem.Server` |
| GBSSH009 | Draft algorithms | `Ssh.Algorithms.Experimental` |
| GBSSH010 | Draft extensions | `Ssh.Extensions.Experimental`, `Ssh.Protocol` |
| GBSSH011 | RFC 4716 revision | `Ssh.Extensions.Experimental.KeyFormat` |
