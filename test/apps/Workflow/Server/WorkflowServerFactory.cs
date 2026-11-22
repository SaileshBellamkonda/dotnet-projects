// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Hosts the app in-process.
/// </summary>
/// <remarks>
/// <strong>Configuration arrives as environment variables, not as an in-memory source.</strong> Same reason as
/// <c>WorkflowApiFactory</c> in <c>Workflow.Api.Tests</c>: <c>Program.cs</c> reads its configuration off
/// <c>builder.Configuration</c> before <c>Build()</c>, and <c>WebApplicationFactory</c> only intercepts at
/// <c>Build()</c> — anything added through <c>ConfigureAppConfiguration</c>/<c>UseSetting</c> would arrive too late
/// and be silently ignored.
/// <para>
/// By default <c>WorkflowApi:BaseAddress</c> is a placeholder and the real HTTP call never happens, because
/// <see cref="WithClient"/> replaces the resolved <see cref="IWorkflowApiClient"/> entirely. Pass a real address
/// (a <c>WorkflowApiFactory</c> booted with <see cref="WebApplicationFactory{TEntryPoint}.UseKestrel(int)"/>, for
/// instance) to talk to an actual hosted API instead — the two browser test projects do this so a real browser drives
/// the real ASP.NET Core pipeline on both ends, not a faked-out client.
/// </para>
/// <para>
/// Users are signed in by the shell's <c>Development</c> mode unless an identity provider is given. With one, the host
/// has to be served over https (see <see cref="UseHttpsKestrel"/>), because the sign-in cookies are secure.
/// </para>
/// <para>
/// Public, unlike its original scope: reused from the browser test projects via a <c>ProjectReference</c>.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from the browser test projects via ProjectReference.")]
public sealed class WorkflowServerFactory : WebApplicationFactory<Program>
{
	private const string BASE_ADDRESS_PLACEHOLDER = "http://localhost/unused";

	private readonly Dictionary<string, string?> _previousVariables = new(StringComparer.Ordinal);
	private readonly CircuitStartGate? _circuitStartGate;
	private X509Certificate2? _certificate;

	/// <summary>Initializes a factory that hosts the app with a default task hub configured.</summary>
	/// <param name="taskHub">The default task hub of the server; the browser project has its own configuration.</param>
	/// <param name="workflowApiBaseAddress">
	/// The API's base address. Defaults to an unreachable placeholder, correct only when paired with
	/// <see cref="WithClient"/>.
	/// </param>
	/// <param name="renderMode">The <c>Ui:RenderMode</c> of the host.</param>
	/// <param name="identityProvider">
	/// The identity provider to sign users in with (<c>Authentication:Mode</c> <c>Oidc</c>), or <see langword="null"/>
	/// for the <c>Development</c> mode.
	/// </param>
	/// <param name="scope">The <c>Authentication:Oidc:Scope</c> of that sign-in.</param>
	/// <param name="circuitStartGate">The gate that holds the start of the circuits, or <see langword="null"/> to let them start at once.</param>
	/// <param name="environment">
	/// Further settings of the host, by their environment variable name (<c>Ui__Proxy__PathBase</c>, for instance), or
	/// <see langword="null"/> for none. They are set after the others, so one of them replaces a setting above; each is restored on disposal.
	/// </param>
	public WorkflowServerFactory(
		string taskHub = "default",
		Uri? workflowApiBaseAddress = null,
		UiRenderMode renderMode = UiRenderMode.Server,
		Uri? identityProvider = null,
		string scope = "openid profile",
		CircuitStartGate? circuitStartGate = null,
		IReadOnlyDictionary<string, string>? environment = null)
	{
		_circuitStartGate = circuitStartGate;

		// Development also serves the static assets of the referenced projects from where they are built.
		Set("ASPNETCORE_ENVIRONMENT", "Development");
		Set("WorkflowApi__BaseAddress", workflowApiBaseAddress?.ToString() ?? BASE_ADDRESS_PLACEHOLDER);
		Set($"{WorkflowUiOptions.SECTION_NAME}__DefaultTaskHub", taskHub);
		Set("Ui__RenderMode", renderMode.ToString());
		// The tests, the browser suites among them, need no network: the fonts come from the shell's package.
		Set("Ui__UseFontCdn", "false");
		Set("Authentication__Mode", identityProvider is null ? "Development" : "Oidc");

		if (identityProvider is not null)
		{
			Set("Authentication__Oidc__Authority", identityProvider.AbsoluteUri);
			Set("Authentication__Oidc__ClientId", "workflow-ui-tests");
			Set("Authentication__Oidc__ClientSecret", "unused-in-tests");
			Set("Authentication__Oidc__Scope", scope);
		}

		foreach ((string variable, string value) in environment ?? new Dictionary<string, string>())
		{
			Set(variable, value);
		}
	}

	/// <summary>Serves the app on a real Kestrel port over https, with a certificate made for the test.</summary>
	/// <remarks>Call it instead of <see cref="WebApplicationFactory{TEntryPoint}.UseKestrel(int)"/>, then start the server.</remarks>
	public void UseHttpsKestrel()
	{
		_certificate = TestCertificate.CreateForLoopback();
		X509Certificate2 certificate = _certificate;
		UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
	}

	/// <summary>Hosts the app with a fake client standing in for the real one.</summary>
	/// <param name="client">The fake to resolve for <see cref="IWorkflowApiClient"/>.</param>
	/// <returns>A factory whose host resolves the fake. Dispose it, not this one.</returns>
	public WebApplicationFactory<Program> WithClient(FakeWorkflowApiClient client)
		=> WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddSingleton<IWorkflowApiClient>(client)));

	/// <inheritdoc/>
	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		// Framework-level Microsoft.*/System.* logging (request pipelines, DI, hosting lifetime), plus per-SQL-statement
		// Npgsql.Command logging, is noise here: this host's own log output is what a failing test actually needs.
		builder.ConfigureLogging(logging =>
		{
			logging.AddFilter("Microsoft", LogLevel.Warning);
			logging.AddFilter("System", LogLevel.Warning);
			logging.AddFilter("Npgsql.Command", LogLevel.Warning);

			// This test host never configures an HTTPS port for plain requests - the middleware's own warning that it
			// can't determine one is expected on every request, not a signal anything is wrong.
			logging.AddFilter("Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware", LogLevel.None);
		});

		if (_circuitStartGate is { } gate)
		{
			builder.ConfigureTestServices(services => services.Configure<HubOptions>(options => options.AddFilter(gate)));
		}

		// Nothing here for *configuration* - see this type's remarks. Service overrides are a different door and land in
		// time: the local identity provider listens on plain http, which a real one must not.
		builder.ConfigureTestServices(static services => services.Configure<OpenIdConnectOptions>(
			OpenIdConnectDefaults.AuthenticationScheme,
			static oidc => oidc.RequireHttpsMetadata = false));
	}

	/// <inheritdoc/>
	/// <remarks>The host is stopped first; each variable then gets the value it had before, which is none when it had none.</remarks>
	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
		{
			foreach ((string variable, string? value) in _previousVariables)
			{
				Environment.SetEnvironmentVariable(variable, value);
			}

			_previousVariables.Clear();
			_certificate?.Dispose();
			_certificate = null;
		}
	}

	private void Set(string variable, string value)
	{
		_ = _previousVariables.TryAdd(variable, Environment.GetEnvironmentVariable(variable));
		Environment.SetEnvironmentVariable(variable, value);
	}
}
