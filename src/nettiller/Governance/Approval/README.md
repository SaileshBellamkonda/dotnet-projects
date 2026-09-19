# GoldBull.NetTiller.Governance.Approval

Lets your application approve or deny each NetTiller operation with one function, for example by checking a change
window or a ticket system.

## Install

```shell
dotnet add package GoldBull.NetTiller.Governance.Approval
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureGovernance(static governance => governance.AddCallbackApproval(ApproveAsync));

static ValueTask<ApprovalDecision?> ApproveAsync(DeviceOperationContext context, CancellationToken cancellationToken)
{
    // No policy asked for an approval of this call.
    if (context.ApprovalReasonCodes.Count == 0)
    {
        return ValueTask.FromResult<ApprovalDecision?>(ApprovalDecision.Allow());
    }

    // Approve only the reason codes that this function really checks.
    bool open = DateTime.UtcNow.Hour is >= 1 and < 4;

    return ValueTask.FromResult<ApprovalDecision?>(open
        ? ApprovalDecision.Approve(["change.shutdown"])
        : ApprovalDecision.Deny("change.window-closed"));
}
```

- The callback is asked for every operation kind, reads included.
- It fails closed: an exception, a `null` answer or no answer within `NetTillerOptions.ApprovalTimeout` denies the call.
- `RemoveCallbackApproval()` takes it out again.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- To ask for approval by rule: `GoldBull.NetTiller.Governance.PolicyEngine`.

## Documentation

[Governance packages guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/04d-governance-packages.md)
