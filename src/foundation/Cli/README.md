# GoldBull.Cli

Combines [Spectre.Console.Cli](https://spectreconsole.net/) with the .NET generic host. You register services,
configuration and logging as in any host application, and your command classes get them through their constructors.
Ctrl+C and process exit cancel the token of the running command.

## Install

```bash
dotnet add package GoldBull.Cli
```

## Usage

```csharp
using GoldBull.Cli;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;

IHostCommandApplicationBuilder builder = HostCommandApp.CreateApplicationBuilder(args);
builder.Services.AddSingleton<Greeting>();
builder.Configure(config => config.AddCommand<GreetCommand>("greet"));

return await builder.Build().RunAsync();

sealed class Greeting
{
    public string Text => "Hello";
}

sealed class GreetCommand(Greeting greeting, IAnsiConsole console) : AsyncCommand
{
    protected override Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        console.WriteLine(greeting.Text);
        return Task.FromResult(0);
    }
}
```

`HostCommandApp.CreateApplicationBuilder` registers an `IAnsiConsole` and returns an `IHostApplicationBuilder`, with
`Services`, `Configuration`, `Environment`, `Logging` and `Metrics`. `HostCommandApp.CreateEmptyApplicationBuilder`
starts from an empty host instead. The command-line arguments go to Spectre.Console.Cli, not to the host
configuration.

## What you also need

Nothing beyond this package. `Spectre.Console.Cli` and `Microsoft.Extensions.Hosting` are installed with it. The
package is not compatible with trimming or native AOT.
