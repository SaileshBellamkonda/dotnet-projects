# CustomSteps

A workflow of your own over the [OpsRotaPlus steps](../../../../docs/guide/opsrotaplus/index.md#workflow-step-contracts):
it finds who is available and tells them. E-mail, SMS and phone calls are stand-ins that write what they are asked to the
console.

## What it shows

- Calling the steps from your workflow with `context.CreateClient<...>()`: find who is available, send an e-mail, send an
  SMS, make a call and ask how it went.
- Going on to the next person while a call is not answered, by excluding those already tried.
- Registering the steps with `AddOpsRotaPlusSteps` and your workflow beside them.
- Your own adapters behind the e-mail, SMS and phone contracts.

The workflow is `ReachSomebodyWorkflow.cs`. It takes an assignment group, a subject, a message and whether it is urgent.

## How to run

With a container engine (Docker or a compatible one), from the root of the repository:

```bash
dotnet run --project samples/OpsRotaPlus/Workflow/CustomSteps
```

To use a database of your own, apply the `core`, `opsrotaplus` and `workflow` scripts to it
([Database setup](../../../../docs/guide/database-setup.md)) and set `Sample__PostgreSql__ConnectionString`.

## What you see

Three runs, after the lines of the container:

```text
email to steps-ben@example.invalid: Certificate expires next month
Certificate expires next month: email, 1 tried.
sms to +15555550101: Payments are failing
call to +15555550101: The payment service answers errors.
sms to +15555550102: Payments are failing
call to +15555550102: The payment service answers errors.
Payments are failing: phone, 2 tried.
Payments are failing: none, 0 tried.
```

A matter that can wait is mailed to one person. An urgent one is texted and called; the stand-in leaves the first call
unanswered, so the second person is tried. The last run is for a group with nobody on shift. The two people take turns,
so who comes first can differ.
