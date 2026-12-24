# Host key rotation for SSH

With host key rotation a server tells its clients which host keys it has, and a client records a new one once the server
has proved that it holds it. A server can then replace a host key without its clients being asked to trust it by hand.
`Ssh.HostKeys.Rotation` implements `draft-ietf-sshm-hostkey-update-02`. The package is under development and not
published.

## Turning it on

Referencing the package changes nothing. Add it to a client, a server or both:

```csharp
#pragma warning disable GBSSH007 // Host key rotation is experimental.
ISshClientBuilder client = services.AddSshClient();
client.ConfigureAuthentication(authentication => authentication.UseKnownHostStore("MyApplication", knownHosts));
client.AddHostKeyRotation("MyApplication");

ISshServerBuilder server = services.AddSshServer();
server.AddHostKeyRotation("MyApplication");
#pragma warning restore GBSSH007
```

A named client or server takes it up under its own name, with its own settings.

## What the server does

After authentication the server sends the plain host keys of the connection, each once. Certificates are not sent. When
a client asks, it signs a proof for each key asked for, in order. It signs nothing when the request names a key it did
not send, names a key twice or holds too many keys, and it never signs with `ssh-rsa`. A proof request goes to the
authorization policy of the server as the global request `hostkeys-prove` (or `hostkeys-prove-00@openssh.com`).

A client that announces `hostkeys` is addressed by the standard names, any other client by the vendor names that came
before them (`hostkeys-00@openssh.com`).

## What the client does

A client learns keys only where its trust stands already: the verifier trusted the plain host key of the connection, and
the known-hosts store of the client holds that key for the same host and port. A connection learns nothing when:

- an unknown-key policy accepted the key, even if the policy then recorded it;
- the server showed a certificate, or the store does not hold the key the verifier trusted;
- no known-hosts store is registered, or the store marks the key revoked.

The client takes one advertisement from a connection. It asks for proof of the listed keys that its store says nothing
about, so a revoked key is neither asked for nor added. Every signature has to verify over this session before the first
key is recorded; one failure, or a refusal, records none. A store that cannot be written is logged, and the connection
goes on.

The store holds the revocations this rule reads. A revocation that only the verifier knows, such as a revocation list,
still applies when the key is presented.

## Replacing a host key

1. Add the new key to the server next to the old one.
2. Clients record the new key on their next connection.
3. When your clients have connected, remove the old key from the server.

A client keeps the old key in its store unless `RemoveUnlistedKeys` is set.

## Settings

| Setting | Default | Meaning |
|---------|---------|---------|
| `RemoveUnlistedKeys` | `false` | A client forgets the trusted keys of a host and port that its server no longer lists. It never removes the key of the connection, a certificate authority or a revocation, and removes nothing when a proof fails. |
| `MaximumAdvertisedKeys` | `16` | The most keys of one advertisement or proof request, from 1 to 1024. A larger advertisement is ignored and a larger request fails. |

Where one application holds a client and a server of one name, each has its own settings: set them in the delegate of
the side that uses them. A call for both sides sets both. Settings bound under the name of the builder alone reach
neither.

```csharp
#pragma warning disable GBSSH007 // Host key rotation is experimental.
client.AddHostKeyRotation("MyApplication", options => options.RemoveUnlistedKeys = true);
#pragma warning restore GBSSH007
```

Turn removal on only for a store that one server name owns: a name that stands for several servers with different keys
would make each server remove the keys of the others.

The log records name no user, key or address; [SSH telemetry and logs](telemetry.md) lists them.

## Experimental status

The feature is specified by Internet-Drafts only, so the whole `Ssh.HostKeys.Rotation` assembly and the connection hook
contracts it uses (`ISshClientConnectionHook`, `ISshServerConnectionHook` and the types they take and return) are marked
experimental with the diagnostic id `GBSSH007`. Code that uses one of these types gets that id as a compile error. To
accept that the API can still change, suppress that id only, in the smallest scope that needs it, as the examples above
do.
