// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;

namespace GoldBull.Web.DTFx.Frontend;

/// <summary>
/// Entry point of the Durable Task management sample: an ASP.NET Core host that serves the Durable Task REST API and the Durable Task UI, and reads and writes
/// orchestrations in the store of <c>samples/Web/DTFx/Backend</c> over gRPC.
/// </summary>
/// <remarks>
/// <para>
/// The backend address is the <c>Sample:BackendUrl</c> setting. It defaults to <c>https://localhost:9001</c>, and on macOS (whose Kestrel has no ALPN support) to the unencrypted
/// HTTP/2 listener <c>http://localhost:9000</c>. An <c>http://</c> address switches on unencrypted HTTP/2 for the process. The development certificate of the backend is
/// accepted without being trusted, and only when the backend address is loopback; no other address is exempted from certificate validation.
/// </para>
/// <para>
/// This host is a local development sample: it turns the REST API's authorization off and allows any origin, so it must not be exposed beyond the local machine.
/// </para>
/// </remarks>
internal static class Program
{
	/// <summary>The configuration key of the address of the Durable Task backend.</summary>
	private const string BACKEND_URL_KEY = "Sample:BackendUrl";

	/// <summary>The default backend address: the HTTPS listener of the backend sample.</summary>
	private const string DEFAULT_BACKEND_URL = "https://localhost:9001";

	/// <summary>The default backend address on macOS: the unencrypted HTTP/2 listener of the backend sample.</summary>
	private const string UNENCRYPTED_BACKEND_URL = "http://localhost:9000";

	/// <summary>The route of the health endpoint.</summary>
	private const string HEALTH_ROUTE = "/health";

	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

		IServiceCollection services = builder.Services;

		Uri backend = builder.Configuration.GetValue<Uri>(BACKEND_URL_KEY)
			?? new Uri(RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? UNENCRYPTED_BACKEND_URL : DEFAULT_BACKEND_URL);
		if (string.Equals(backend.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
		{
			// Plain HTTP/2 (h2c) needs this switch, and it has to be set before the first channel is created.
			AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);
		}

		IHttpClientBuilder httpClientBuilder = services.AddDurableTaskServerStorageGrpc(options => options.BaseAddress = backend);

		// Local development only: the sample backend uses the ASP.NET Core development certificate, so certificate errors are accepted for a loopback
		// backend and for no other address.
		if (backend.IsLoopback)
		{
			httpClientBuilder.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
			{
				ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
			});
		}

		services.AddDurableTaskClient();

		// Sample only: no authentication is configured, so the REST API is opened up for the local UI.
		services.AddDurableTaskApi(options => options.DisableAuthorization = true);
		services.AddDurableTaskUi();

		services.AddCors(cors => cors.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().WithMethods("GET", "POST", "DELETE")));
		services.AddHealthChecks();

		WebApplication application = builder.Build();

		application.UseRouting();
		application.UseCors();
		application.MapDurableTaskApi();
		application.UseDurableTaskUi();
		application.MapHealthChecks(HEALTH_ROUTE);

		await application.RunAsync().ConfigureAwait(false);
	}
}
