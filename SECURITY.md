# Security policy

## Supported versions

| Version | Security fixes |
|---|---|
| The latest release and `main` | Yes |
| Earlier releases | No |

Until the first release, report against `main`.

## Reporting a vulnerability

Either way is accepted:

- **Privately**, with GitHub private vulnerability reporting: open the repository's **Security** tab and choose
  **Report a vulnerability**, or go to <https://github.com/SaileshBellamkonda/dotnet-projects/security/advisories/new>.
- **Publicly**, with a [GitHub issue](https://github.com/SaileshBellamkonda/dotnet-projects/issues).

Private reporting is not required. It is worth choosing when the flaw can be exploited before a fix is available.

Include:

- the package or project, and the version or commit;
- what an attacker can do, and what they need in order to do it;
- the steps or a small program that reproduces it;
- any configuration that matters.

Do not put real credentials, device configurations, host names or personal data in a report, public or private.
Replace them with placeholders.

## What happens next

The project is maintained on a best-effort basis. The maintainer confirms the report, assesses it and works on a fix. A
private report is handled in a private security advisory, published with the release that carries the fix. You are
credited unless you ask not to be.

## Scope

In scope: the code in this repository and the packages built from it.

Out of scope:

- A vulnerability in a third-party dependency or vendored file that this repository does not change: report it to that
  project. Do tell us when a version used here is affected.
- Software that you install under its own license, such as SAP NCo.
- The placeholder credentials and test doubles under `samples/` and `test/`. The applications under `samples/` are
  demos and are not packaged.

How NetTiller handles device credentials, host keys and session transcripts is described in its
[security model](docs/guide/nettiller/09-security-model.md).
