# GoldBull.OpsRotaPlus.Ui

The screens of the GoldBull OpsRotaPlus product for Blazor, as a UI module that any shell can host: who is on call now,
the alerts with their deadline, history and actions, the schedule with hand-overs, escalation levels, SLA targets,
automation rules, users and groups, and calendar feeds. The pages are routed below `opsrotaplus`, work at the width of a
phone and show times in the viewer's time zone. They call the OpsRotaPlus REST API and nothing else.

## Setting it up

```csharp
builder.Services.AddOpsRotaPlusUi(builder.Configuration);
```

`OpsRotaPlusApi:BaseAddress` says where the API is; `Scopes` or `Resource` in the same section ask for the token it needs.
The host registers an authorization policy for each of `opsrotaplus.read`, `opsrotaplus.respond`, `opsrotaplus.manage`
and `opsrotaplus.admin`. The screens offer only what those policies allow; the API enforces its own.

The pages render on the server.
