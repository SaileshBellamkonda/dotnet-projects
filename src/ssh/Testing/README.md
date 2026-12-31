# GoldBull.Ssh.Testing

Test doubles and contract scenarios for code that uses or extends the SSH libraries.

## Install

Not published yet. Once it is:

```bash
dotnet add package GoldBull.Ssh.Testing
```

## Use

`SshFakeServer`, `SshFakeClient` and `SshTestLink` work in memory, and the `Ssh*ContractScenarios` sets check a plug-in.
Reference it from test projects only.

`SshFakeServer.StartAsync(link, configure, cancellationToken)` takes an optional `configure` that adds to the server
through its builder, for example middleware. Pass the token by name.

## Documentation

[SSH guide: extending SSH](https://saileshbellamkonda.github.io/dotnet-projects/ssh/extensibility.html)
