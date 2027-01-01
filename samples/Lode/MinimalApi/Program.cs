// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Lode.Sample.MinimalApi;

bool demo = args.Contains("--demo", StringComparer.Ordinal);

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
if (demo)
{
	// A free loopback port, and no log lines between the printed requests.
	builder.WebHost.UseUrls("http://127.0.0.1:0");
	builder.Logging.ClearProviders();
}

builder.Services.AddProblemDetails();
builder.Services.AddLode(BookContext.Default);

WebApplication app = builder.Build();
await using ConfiguredAsyncDisposable appScope = app.ConfigureAwait(false);

// Gives a body to the error statuses that have none, such as unreadable JSON and 415: problem details when the client
// accepts them, otherwise plain text.
app.UseStatusCodePages();
app.MapBooks();

if (!demo)
{
	await app.RunAsync().ConfigureAwait(false);
	return;
}

await app.StartAsync().ConfigureAwait(false);
await Demo.RunAsync(app.Urls.First()).ConfigureAwait(false);
await app.StopAsync().ConfigureAwait(false);
