# SSH quick start sample

A server and a client in one process, on a free port of `127.0.0.1`:

- the server has a host key, an authorized-keys file, an access policy and a command handler,
- the client trusts the host key through a known-hosts file, logs in with a public key and runs a command,
- a key that is not authorized is refused.

The keys are made at run time and the files are removed at the end. The command handler starts no process; a real server
would use `UseTerminalHandler` of `Ssh.Server.Terminal`.

```bash
dotnet run --project samples/Ssh/QuickStart
```

The program ends by itself and exits with 0 when everything held.
