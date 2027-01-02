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
- The engine runs Linux containers and applies every limit. A run fails on a Windows engine, and on an engine that says it
  drops a limit, such as one whose kernel cannot limit processes or swap (`docker info` then warns `No swap limit support`).
  For swap alone, `AllowSwap` lifts this.

## 2. Set it up

The step runs the `docker` command, so the worker needs the Docker command line on its `PATH`; the daemon can run
elsewhere on the same machine. The commands do not read the worker's Docker configuration, so its proxy settings are not
added to containers.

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
| `Endpoint` | found by `docker` | `unix`, `npipe` or a loopback address |
| `MemoryLimitBytes` | 512 MiB | Memory of one container, swap included unless `AllowSwap` is set |
| `AllowSwap` | `false` | Containers keep the memory limit and may swap without one; needed on an engine that cannot limit swap |
| `NanoCpus` | 1,000,000,000 | One processor |
| `PidsLimit` | 256 | Processes of one container |
| `AllowNetwork` | `false` | Whether containers get the bridge network; without it they have none |
| `DefaultTimeout`, `MaxTimeout` | 10 minutes, 1 hour | The time of a run, and the most a request may ask for |
| `MaxLogLength` | 65,536 | The characters of the logs that are returned, from their end |

Without `Endpoint` the step takes `DOCKER_HOST` or the Docker context, and the step judges that address in the same way.
An engine on another machine, `https` included, is refused: the step sends no certificate, so such an engine would have to
take anyone's calls.

> [!WARNING]
> With `AllowNetwork` a container reaches what the engine's bridge network reaches: services of the host, other
> containers, the private network and the metadata service of a cloud machine, which can hand out credentials. Block those
> at the engine if images or their callers are not trusted with them.

### 2.1 Which images run

An entry is an image with a tag or a digest, and is compared as written: `alpine:3.22` does not allow
`docker.io/library/alpine:3.22`. `*` stands for text without `/`, `:` and `@` in the last part of the path or in the tag,
so `registry.example.com/tools/*:1.4` allows the tools of one folder. A tag can be moved to other content by whoever owns
it: allow a digest, `name@sha256:...`, where that matters. With `*` in the tag, a request picks any tag of that name that
is on the engine, an old or a locally built one included: give secrets to exact tags or digests.

The step does not pull. Pull the allowed images on the engine yourself, with the registry sign-in you choose.

### 2.2 Secrets

`SecretEnvironment` names the variables the step fills from `secret:` references. A request cannot name one of them. Their
values are replaced with `[redacted]` in the logs and in errors. A value that the program changes, for example by encoding
it, is not found.
Each secret is looked for as given, trimmed, with LF and with CRLF line ends, as a JSON text writes it, and line by
line for lines of eight characters or more. Whoever can reach the engine can read the variables of a running container.

No secret is on a command line. While a container is created, its variables are in a temporary file that only the worker's
account can read, and those with several lines are in the environment of the `docker` process. A worker that is killed in
that moment leaves the file behind, as `berth-*.env` in its temporary folder.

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
is a result, not a failure: check `ExitCode`. `OmitOutput` leaves the logs out. The command and the plain environment
names are arguments of the `docker` process, which other accounts of the worker machine can list.

The operating system limits what a process takes: 128 KiB for one argument or one environment value on Linux, and 32,767
characters for the whole command line on Windows. A run that needs more fails. A variable of a request whose value has
several lines, or 64 KiB or more, is set in the environment of the `docker` process, so such a value is refused for names
that would change how `docker` runs, such as `PATH`, `HOME`, `GODEBUG`, `*_PROXY`, `DOCKER_*`, `OTEL_*`,
`GRPC_*`, `SSLKEYLOGFILE`, `TEMP` and the folder variables of Windows.

A refusal that another attempt cannot change, such as one of the options or of the request, is marked as not retriable.
An unexpected failure names only the step and the type of the exception.

### 3.1 The key

The key names the container within its workflow instance: another instance with the same key has a container of its own.
Give each run of one instance its own key.

- A repeat with the same key, image, command and environment waits for the container that is still there, so a step that
  runs again after a worker stopped does not start a second one.
- A repeat with the same key and another of these fails, and returns nothing of the other run.
- The one that created the container removes it when its step ends, however it ends. A repeat that waited removes it after
  it has read the result; when it times out or is cancelled, the container stays.
- When two run at once, the one that finds the container gone fails for good and does not run the image again.
- A repeat after the container was removed runs the image again: the step is not safe to repeat, so give it one attempt.

A container whose worker stops for good, and that nothing repeats, stays on the engine; its label is
`goldbull.container-run`.

### 3.2 Logs

The engine keeps the logs in two files of 10 MiB. When a container wrote so much that the older one can be gone, or more
than `MaxLogLength`, `Truncated` is `true` and the logs hold the end. The logs are the standard output, followed by the
standard error; the order between the two is not kept. When they are longer than `MaxLogLength`, each has half of it, and
what one does not use goes to the other.

A registration with a key, such as `AddContainerSteps("tools")`, has its own options, and its step is
`tools/Container/Run`.
