// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

using GoldBull.Lode.Sample.HttpClientDemo;

// The server: a tiny catalog on a free loopback port. It takes small bodies only, so that the demo can show a refusal.
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Services.AddLode(ProductContext.Default, static options => options.Limits = new LodeLimits { MaxDocumentBytes = 64 });

ConcurrentDictionary<int, Product> products = new() { [1] = new Product(1, "Anvil", 49.50m) };
WebApplication server = builder.Build();
await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(false);
server.MapGet("/products/{id:int}", (int id) => products.TryGetValue(id, out Product? product)
	? (IResult)LodeResults.Ok(product)
	: Results.NotFound());
server.MapPost("/products", (LodeBody<Product> body) =>
{
	products[body.Value.Id] = body.Value;
	return LodeResults.Create(body.Value, StatusCodes.Status201Created);
});
await server.StartAsync().ConfigureAwait(false);

// The client, with its own host, as in another application. AddLode makes it ask for Lode and bounds what it buffers.
HostApplicationBuilder application = Host.CreateApplicationBuilder(args);
application.Logging.ClearProviders();
application.Services.AddSingleton(ProductContext.Default);
application.Services.AddHttpClient<CatalogClient>(client => client.BaseAddress = new Uri(server.Urls.First()))
	.AddLode(ProductContext.Default);

using (IHost host = application.Build())
{
	CatalogClient catalog = host.Services.GetRequiredService<CatalogClient>();

	Console.WriteLine($"get 1: {await catalog.GetAsync(1).ConfigureAwait(false)}");
	Console.WriteLine($"add 2: {await catalog.AddAsync(new Product(2, "Rope", 7.25m)).ConfigureAwait(false)}");
	Console.WriteLine($"get 2: {await catalog.GetAsync(2).ConfigureAwait(false)}");

	await ShowFailureAsync("get 9", token => catalog.GetAsync(9, token)).ConfigureAwait(false);
	await ShowFailureAsync("add 3", token => catalog.AddAsync(new Product(3, new string('x', 100), 1m), token)).ConfigureAwait(false);
}

await server.StopAsync().ConfigureAwait(false);

// A failed call raises LodeHttpException, with the status and, when the server sent problem details, its diagnostics.
static async Task ShowFailureAsync(string name, Func<CancellationToken, Task<Product>> call, CancellationToken cancellationToken = default)
{
	try
	{
		await call(cancellationToken).ConfigureAwait(false);
	}
	catch (LodeHttpException exception)
	{
		Console.WriteLine($"{name}: failed with status {(int?)exception.StatusCode}");
		foreach (LodeDiagnostic diagnostic in exception.Diagnostics)
		{
			Console.WriteLine($"  {diagnostic.Code} {diagnostic.Message}");
		}
	}
}
