// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.DTFx.Backend;

/// <summary>
/// Entry point of the Durable Task backend sample: an ASP.NET Core host that serves the Durable Task storage API over gRPC, backed by an in-memory EF Core database.
/// </summary>
/// <remarks>
/// <para>
/// Workers and clients (for example <c>samples/Web/NetTillerDTFxWorker</c> and <c>samples/Web/DTFx/Frontend</c>) reach this host through <c>AddDurableTaskServerStorageGrpc</c>.
/// The endpoints are configured in <c>appsettings.json</c>: <c>https://localhost:9001</c> serves HTTP/1.1 and HTTP/2 (gRPC negotiates HTTP/2 through ALPN, and a plain
/// HTTP/1.1 probe can read <c>/health</c>) and <c>http://localhost:9000</c> serves unencrypted HTTP/2 (h2c), for platforms without ALPN support.
/// </para>
/// <para>
/// Everything lives in memory: stopping the host discards every orchestration instance. This is a local development sample, not a deployment model.
/// </para>
/// </remarks>
internal static class Program
{
	/// <summary>The name of the in-memory database that holds the orchestration state for the life of the process.</summary>
	private const string IN_MEMORY_DATABASE_NAME = "dtfx-sample";

	/// <summary>The route of the health endpoint.</summary>
	private const string HEALTH_ROUTE = "/health";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

		IServiceCollection services = builder.Services;

		services.AddGrpc();
		services.AddDurableTaskEFCoreStorage()
			.UseInMemoryDatabase(IN_MEMORY_DATABASE_NAME);
		services.AddDurableTaskServer(server => server.AddGrpcEndpoints());
		services.AddHealthChecks();

		WebApplication application = builder.Build();

		application.UseRouting();
		application.MapDurableTaskServerGrpcService();
		application.MapHealthChecks(HEALTH_ROUTE);

		await application.RunAsync().ConfigureAwait(false);
	}
}
