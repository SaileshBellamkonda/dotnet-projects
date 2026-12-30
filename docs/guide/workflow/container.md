# Running containers

> **Scope**: the `Container/Run` step of `GoldBull.Workflow.Steps.Container`, which runs an image the host allows.

## 1. Before you use it

> [!WARNING]
> The step talks to a container engine. Whoever can reach the socket of an engine has root access to its host. Run the
> step on a dedicated worker, or give it a rootless engine or an engine on a machine of its own.

- No image runs until it is listed.
- The request holds no mount, privilege, network mode or user. The step drops all capabilities, forbids new privileges,
  mounts nothing from the host and never uses the host network.
- The image, command and plain environment values are kept in the workflow history. Put no secret in them.
- The disk that a container writes to is not limited.

## 2. Set it up

```bash
dotnet add package GoldBull.Workflow.Steps.Container
```

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.Configure<ContainerStepOptions>(options =>
{
    ContainerImageOptions report = new() { Image = "registry.example.com/tools/report:1.4" };
    report.SecretEnvironment["API_TOKEN"] = "secret:env:REPORT_API_TOKEN";
    options.AllowedImages.Add(report);
});
builder.Services.AddWorkflowWorker(worker => worker.AddContainerSteps());
```

| `ContainerStepOptions` | Default | Meaning |
|---|---|---|
| `AllowedImages` | empty | The images that may run, each with the secrets it gets |
| `Endpoint` | found by the client | `unix`, `npipe`, a loopback address or `https`; plain `tcp` to another host is refused |
| `MemoryLimitBytes` | 512 MiB | Memory of one container, swap included |
| `NanoCpus` | 1,000,000,000 | One processor |
| `PidsLimit` | 256 | Processes of one container |
| `AllowNetwork` | `false` | Whether containers get the bridge network; without it they have none |
| `DefaultTimeout`, `MaxTimeout` | 10 minutes, 1 hour | The time of a run, and the most a request may ask for |
| `MaxLogLength` | 65,536 | The characters of the logs that are returned, from their end |

With an `https` endpoint the client sends no certificate of its own.

### 2.1 Which images run

An entry is an image with a tag or a digest, and is compared as written: `alpine:3.22` does not allow
`docker.io/library/alpine:3.22`. `*` stands for text without `/`, `:` and `@` in the last part of the path or in the tag,
so `registry.example.com/tools/*:1.4` allows the tools of one folder. A tag can be moved to other content by whoever owns
it: allow a digest, `name@sha256:...`, where that matters.

The step does not pull. Pull the allowed images on the engine yourself, with the registry sign-in you choose.

### 2.2 Secrets

`SecretEnvironment` names the variables the step fills from `secret:` references. A request cannot name one of them. Their
values are replaced with `[redacted]` in the logs and in errors. A value that the program changes, for example by encoding
it, is not found. Whoever can reach the engine can read the variables of a running container.

An image with secrets takes no `Command` and no `Environment` from a request. `AllowRequestInput` on the entry allows both.

> [!WARNING]
> Who may choose the command or a variable of an image can make it print its secrets in a form that is not redacted, or
> send them away when the network is allowed. Set `AllowRequestInput` only where every workflow author may know them.

## 3. Run a container

```csharp
IContainerSteps containers = context.CreateClient<IContainerSteps>();

ContainerRunResultV1 result = await containers.RunV1Async(new ContainerRunRequestV1
{
    Image = "registry.example.com/tools/report:1.4",
    Key = context.Instance.InstanceId,
    Command = ["report", "--month", input.Month],
});
```

`Command` replaces the command of the image; its entry point stays. A command that ends with another exit code than zero
is a result, not a failure: check `ExitCode`. `OmitOutput` leaves the logs out.

### 3.1 The key

The key names the container. Give each run its own, for example the instance id and the place in the workflow.

- A repeat with the same key, image, command and environment waits for the container that is still there, so a step that
  runs again after a worker stopped does not start a second one.
- A repeat with the same key and another of these fails, and returns nothing of the other run.
- The container is removed when the step ends. A repeat after that runs the image again: the step is not safe to repeat,
  so give it one attempt.

A run that takes too long, or a cancelled step, stops and removes the container. A container whose worker stops for good
stays on the engine; its label is `goldbull.container-run`.

A registration with a key, such as `AddContainerSteps("tools")`, has its own options, and its step is
`tools/Container/Run`.
