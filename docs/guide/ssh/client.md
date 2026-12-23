# SSH client connections

`Ssh.Client` connects, pools connections and can make a lost one again. The package is under development and not
published yet. Two points about the pool are easy to read more into than it does.

## Host keys across a reconnect

While reconnecting is enabled, a connection that replaces a lost one accepts no unknown host key other than the lost
one's, whatever the policy for unknown keys says. A key that the verifier trusts is accepted as always. After an unknown
key was refused this way, the restriction holds until a connect of the same identity succeeds. The pool does not store
the key: keeping a server's key for longer is the job of a known-hosts store.

## One credential set is one identity

Connections are shared only between callers that use the same `SshCredentialSet` instance, and what its methods return
is not looked at. A method that takes its secret from a provider which answers each caller differently is still part of
one identity: callers that share the set share connections, logged in with whatever the provider gave when a connection
was made. Give each caller a set of its own to keep them apart.
