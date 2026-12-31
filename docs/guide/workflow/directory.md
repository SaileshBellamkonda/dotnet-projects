# Managing LDAP and Entra ID directories

> **Scope**: the `Ldap/*` steps of `GoldBull.Workflow.Steps.Ldap` and the `Entra/*` steps of
> `GoldBull.Workflow.Steps.Entra`, which manage users and group membership within what the host allows.

## 1. Before you use it

> [!WARNING]
> These steps create accounts, change groups and disable users. A workflow author can name any connection and any entry
> the worker admits. Run them on a dedicated worker, and give the account or application of the connection no more rights
> than the workflows need. The allow lists are a second limit, not the only one.

- Everything is refused until it is listed: trees or domains first, then each write.
- Request values are kept in the workflow history and are visible there, attribute and property values included.
- No step sets or returns a password.
- A step cannot tell that an approval happened. Ask for one in the workflow before a step that needs it.

## 2. LDAP and Active Directory

```bash
dotnet add package GoldBull.Workflow.Steps.Ldap
```

On Linux and macOS the client needs the system library `libldap`, which small container images do not have. On Debian
and Ubuntu it is in the package `libldap2` (`libldap-2.5-0` in older releases).

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<LdapStepOptions>(options =>
{
    options.AllowedBaseDns.Add("ou=people,dc=example,dc=com");
    options.AllowedBaseDns.Add("ou=groups,dc=example,dc=com");
    options.AllowedGroupDns.Add("cn=staff,ou=groups,dc=example,dc=com");
    options.AllowedWriteOperations.Add("AddGroupMember");
});
builder.Services.AddWorkflowWorker(worker => worker.AddLdapSteps());
```

```json
{
  "Connections": {
    "directory": {
      "Type": "ldap",
      "Host": "dc1.example.com",
      "Auth": { "UserName": "cn=workflow,dc=example,dc=com", "Password": "secret:env:LDAP_PASSWORD" }
    }
  }
}
```

| Setting of the connection | Default | Meaning |
|---|---|---|
| `Host` | none | The server, a name or an address |
| `Port` | 636, or 389 without `Ldaps` | The port |
| `Tls` | `Ldaps` | `Ldaps`, `StartTls` or `None`; `None` needs `AllowPlaintext` |
| `Auth:UserName`, `Auth:Password` | none | The bind name and password; both are required |

The server certificate is checked against the trusted authorities of the system, or against
`TrustedCertificateDirectory`, which Windows does not support. The configuration of `libldap` on the worker, such as
`ldap.conf` or the `LDAPTLS_REQCERT` variable, can weaken that check: keep it out of the image.

With `StartTls`, the step first sends a request that holds nothing, to open the connection, and signs in only after TLS
has started. A server that accepts no request before a sign in cannot be used with `StartTls`; use `Ldaps`.

| `LdapStepOptions` | Default | Meaning |
|---|---|---|
| `AllowedBaseDns` | empty | The trees the steps work in |
| `AllowedGroupDns` | empty | The groups whose members may change; each must lie in an allowed tree |
| `ReadableAttributes` | name, mail and account name attributes | What is returned and may be named in a filter; an empty list allows none |
| `WritableAttributes` | empty | What `CreateEntry` and `SetAttributes` may write |
| `AllowedWriteOperations` | empty | `CreateEntry`, `SetAttributes`, `AddGroupMember`, `RemoveGroupMember`, `EnableUser`, `DisableUser`, `Move` |
| `AllowedObjectClasses` | empty | The classes `CreateEntry` may give an entry, superior classes named in a request included |
| `AllowNestedGroups` | `false` | Whether `AddGroupMember` may add a group |
| `MaxResults` | 100 | The most entries of a search, up to 1000 |
| `AllowPlaintext` | `false` | Whether a connection may go without TLS |
| `TrustedCertificateDirectory` | none | Certificate authorities to trust instead of those of the system |
| `Timeout` | 30 seconds | The time of one call |

The default readable attributes are `cn`, `name`, `displayName`, `givenName`, `sn`, `mail`, `uid`, `sAMAccountName` and
`userPrincipalName`. `objectClass` is not among them: add it if a filter has to name it. A filter is judged like a result,
because it tells what a value holds.

Password attributes, their hashes and recovery keys are never read, filtered on or written. The general writes also refuse
`objectClass`, membership, account control, service principal names, delegation, key credentials and permissions,
whatever `WritableAttributes` says.

A search takes a filter of RFC 4515 with placeholders, and the step escapes the values:

```csharp
ILdapSteps ldap = context.CreateClient<ILdapSteps>();

LdapSearchResultV1 found = await ldap.SearchV1Async(new LdapSearchRequestV1(
    "directory", "ou=people,dc=example,dc=com", "(&(sn={0})(mail=*))", [input.Surname]));
```

Extensible matches such as `memberOf:1.2.840.113556.1.4.1941:=` and attribute OIDs are refused.

Distinguished names are compared by their parts, not as text. Only ASCII letters are compared without case: write an
allowed name with the same case of other letters as the server does.

`AddGroupMember` reads the object classes of the member and refuses a group, or an entry whose classes it cannot read,
unless `AllowNestedGroups` is set.

A repeated write succeeds when the wanted state already holds; `Changed` is then `false`. A refusal is taken for that only
when the server's answer and what can be read agree: `RemoveGroupMember` needs "no such attribute" (16), or "unwilling to
perform" (53) from Active Directory, and `Move` needs "no such object" (32). A repeated `Move` cannot tell an entry it moved
from one that never was at the old name while another of the same name is at the new one: check the name with `GetEntry`
first where that matters. `SetAttributes` reports `true`
whenever the server took the write. Members are written to `member`, or to `uniqueMember` for a `groupOfUniqueNames`;
`posixGroup` is not supported. `EnableUser` and `DisableUser` change the account flag of Active Directory and fail on other
servers. There is no delete and no password step.

## 3. Entra ID

```bash
dotnet add package GoldBull.Workflow.Steps.Entra
```

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<EntraStepOptions>(options =>
{
    options.AllowedUserDomains.Add("example.com");
    options.AllowedGroupIds.Add("66666666-7777-8888-9999-000000000000");
    options.AllowedWriteOperations.Add("CreateUser");
    options.WritableProperties.Add("department");
});
builder.Services.AddWorkflowWorker(worker => worker.AddEntraSteps());
```

The connection has the type `entra`, the address `https://graph.microsoft.com/v1.0/` and an authentication that gives a
token for Microsoft Graph, such as OAuth2 client credentials or [Azure sign-in](connections.md).

```json
{
  "Connections": {
    "graph": {
      "Type": "entra",
      "BaseAddress": "https://graph.microsoft.com/v1.0/",
      "Auth": {
        "Kind": "OAuth2",
        "TokenUrl": "https://login.microsoftonline.com/<tenant>/oauth2/v2.0/token",
        "ClientId": "<application id>",
        "ClientSecret": "secret:env:GRAPH_CLIENT_SECRET",
        "Scope": "https://graph.microsoft.com/.default"
      }
    }
  }
}
```

The application needs Microsoft Graph application permissions for the steps it uses:

| Steps | Permission |
|---|---|
| `GetUser`, `FindUsers` | `User.Read.All` |
| `CreateUser`, `UpdateUser` | `User.ReadWrite.All` |
| `SetAccountEnabled` | `User.EnableDisableAccount.All` and `User.Read.All` |
| `AddGroupMember`, `RemoveGroupMember` | `GroupMember.ReadWrite.All` and `User.Read.All` |
| `RevokeSignInSessions` | `User.RevokeSessions.All` and `User.Read.All` |

Check the permission tables of the Microsoft Graph documentation for your tenant. Changing accounts that hold
administrator roles needs a directory role as well: give none unless a workflow has to.

| `EntraStepOptions` | Default | Meaning |
|---|---|---|
| `AllowedUserDomains` | empty | The domains of the principal names the steps read and change |
| `AllowGuests` | `false` | Whether principal names that hold `#EXT#` are read and changed |
| `AllowedGroupIds` | empty | The groups whose members may change |
| `AllowedWriteOperations` | empty | `CreateUser`, `UpdateUser`, `SetAccountEnabled`, `AddGroupMember`, `RemoveGroupMember`, `RevokeSignInSessions` |
| `WritableProperties` | empty | What `UpdateUser`, and `CreateUser` beside its own, may write |
| `MaxResults` | 100 | The most users of a search, up to 999 |

A step that names a user by object id reads the user first and judges the domain of the principal name. A guest has a
principal name in the domain of the tenant, such as `name_other.com#EXT#@tenant.onmicrosoft.com`: such names are refused
unless `AllowGuests` is set. A guest whose principal name was changed does not carry the mark.

`RemoveGroupMember` reports that there was nothing to remove only when Microsoft Graph answers "not found": a membership the
application may not see looks like no membership.

> [!WARNING]
> Dynamic groups and access rules can depend on `department`, `jobTitle` and similar properties. Writing such a property
> can give a user access without any of the group allow lists being asked. List in `WritableProperties` only what no rule
> of your tenant depends on, and check the same for attributes of a directory that drive membership.

`UpdateUser` never writes `passwordProfile`, `userPrincipalName` or `accountEnabled`, and no list opens them.

`CreateUser` gives the new account a random password that nobody learns, and asks for a change at the first sign in. The
user gets access through your reset process, such as self-service password reset or a temporary access pass that an
administrator issues.

A refusal that another attempt cannot change, such as one of the options or of the request, is marked as not retriable.
An unexpected failure names only the step and the type of the exception.

## 4. The connection types are guarded

No other step can use a connection of type `ldap` or `entra`. Naming another step in `AllowedSteps`, such as `Http/Send`,
hands that step the credential without any of the allow lists above: it is bound only by the method and path limits of the
connection.

A registration with a key, such as `AddLdapSteps("hr")`, has its own options, and its steps are `hr/Ldap/...`.
