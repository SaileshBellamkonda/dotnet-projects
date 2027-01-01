# CustomNotifier

A notification adapter of your own: SMS through an HTTP gateway. A stand-in gateway listens on this machine, so nothing
leaves it, and no database is needed.

## What it shows

- Implementing `IOpsRotaPlusSmsNotificationService`, the contract the vendor adapters implement.
- The result rules of the [adapters](../../../docs/guide/opsrotaplus/index.md#results-and-errors): the vendor's id when
  the message is accepted, `null` when the vendor says it is not, and an exception for every other failure. Escalation
  and hand-over notices rely on them.
- Registration as the built-in adapters do it: options validated when the host starts, an optional service key for a
  second adapter, and `IHttpClientFactory` with a timeout.
- Keeping the key, the phone number and the text out of failures and logs.

## How to run

From the root of the repository:

```bash
dotnet run --project samples/OpsRotaPlus/CustomNotifier
```

## What you see

```text
+15555550100: accepted as d0aa96bc...
+000555550100: the gateway did not accept it.
The gateway received for +15555550100: Disk almost full on web-1.
```

## Using it in your host

Register it in place of a vendor adapter, with the address and key of your gateway from your configuration:

```csharp
services.AddGatewaySms(options => configuration.GetSection("GatewaySms").Bind(options));
```

The notification steps and the escalation workflow then send SMS through it. `GatewaySms.cs` holds the whole adapter;
`StandInGateway.cs` is what your vendor replaces.
