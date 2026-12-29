# GoldBull.NetTiller.Protocol.NetConf

The NETCONF protocol package of NetTiller (RFC 6241), for reading and changing the configuration of a network device over
TLS (RFC 7589). It is an endpoint protocol: it is offered beside the session protocol of a credential domain and selects
none, so a device that has no command line can be reached over NETCONF alone. The calls pass the same governance
(approval, command policy, write gate, audit) as a command, and go through the endpoint model and the operation runner of
`NetTiller.Core`.

## Install

```shell
dotnet add package GoldBull.NetTiller.Protocol.NetConf
```

## Usage

```csharp
builder.Services
    .AddNetTiller(options => options.DeviceType = "endpoint_only") // a device that has no command line
    .UseNetConfProtocol();
```

```csharp
public sealed class InterfaceReader(INetConfClient client)
{
    public async Task<string?> ReadAsync(string host, string certificatePem, string keyPem, CancellationToken cancellationToken)
    {
        DeviceTarget target = new(host)
        {
            Credentials = new DeviceCredentials { ClientCertificatePem = certificatePem, ClientCertificateKeyPem = keyPem },
        };

        NetConfResult result = await client.GetConfigAsync(target, NetConfDatastore.Running, cancellationToken: cancellationToken);
        return result.Xml;
    }
}
```

A call needs a device type: set `NetTillerOptions.DeviceType` or `DeviceTarget.DeviceType`, and use `endpoint_only` for a
device with no shell. The default port is 6513. The device authenticates the client by its certificate. The client speaks
TLS 1.2 or later, checks the certificate of the server against the platform store or pins, with revocation checking on,
and offers get, get-config, a change as one transaction, confirmed commit, the datastore operations, kill-session,
capability reading, a connection probe and device type detection.

NETCONF over SSH, notifications and `with-defaults` are not in this release. No real device has been run against the
package, and its behaviour on Windows is not verified.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- Optionally `GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps` or `GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities`
  to call NETCONF from a workflow or a Durable Task orchestration.

## Dependencies

`GoldBull.NetTiller.Core` only. It adds no third-party package; TLS is carried by `System.Net.Security`.

## Native AOT

The package claims Native AOT compatibility. The AOT smoke host of the repository runs the hello exchange, a read and a
confirmed commit over a pair of pipes. The TLS connector is not run natively.

## Documentation

[NETCONF guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/22a-netconf.html)
