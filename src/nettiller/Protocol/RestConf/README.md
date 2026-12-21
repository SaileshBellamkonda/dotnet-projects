# GoldBull.NetTiller.Protocol.RestConf

The RESTCONF protocol package of NetTiller (RFC 8040), for reading and changing the YANG-modelled data of a network
device over HTTPS. It is an endpoint protocol: it is offered beside the session protocol of a credential domain and
selects none, so a device that has no command line can be reached over RESTCONF alone. The calls pass the same
governance (approval, command policy, write gate, audit) as a command, and go through the endpoint model and the
operation runner of `NetTiller.Core`.

## Install

```shell
dotnet add package GoldBull.NetTiller.Protocol.RestConf
```

## Usage

```csharp
builder.Services
    .AddNetTiller(options => options.DeviceType = "endpoint_only") // a device that has no command line
    .UseRestConfProtocol(options => options.RootPath = "/restconf");
```

```csharp
public sealed class InterfaceReader(IRestConfClient client)
{
    public async Task<string?> ReadAsync(string host, CancellationToken cancellationToken)
    {
        RestConfResponse response = await client.GetAsync(
            new DeviceTarget(host), new RestConfRequest { Path = "ietf-interfaces:interfaces" }, cancellationToken);

        return response.Payload?.Content;
    }
}
```

A call needs a device type: set `NetTillerOptions.DeviceType` or `DeviceTarget.DeviceType`, and use `endpoint_only` for a
device with no shell. The default port is 443. The client speaks TLS 1.2 and 1.3 only, trusts the platform store unless
you pin the subject public key of the server, follows no redirect, and supports client certificate, bearer token and
basic authentication. It offers GET, PUT, PATCH, POST, DELETE, YANG Patch (RFC 8072), operations, capability reading, a
connection probe and device type detection.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- Optionally `GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps` or `GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities`
  to call RESTCONF from a workflow or a Durable Task orchestration.

## Dependencies

`GoldBull.NetTiller.Core` only. It adds no third-party package; HTTPS is carried by `System.Net.Http`.

## Native AOT

The package claims Native AOT compatibility, and the claim is measured: the AOT smoke host of the repository references
it, publishes natively with no trim or AOT warning, and a RESTCONF step (reads in JSON and XML, a replacement and a read
of a missing resource) produces the same output as the managed build. That step runs over an in-memory handler. The TLS
and socket handler and the validation of the server certificate are analysed by the native publish but have not been run
natively.

## Documentation

[RESTCONF guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/19-restconf.html)
