// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Class fixture that starts the standalone ASP.NET Core application (see <see cref="StandaloneApp"/>) on a random loopback port, against two scripted Cisco IOS
/// servers, one per credential domain. Replaces the Web sample as the proof of the standalone guarantee (NetTiller never needs the workflow engine): nothing here depends on <c>samples/</c>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class StandaloneWebHostFixture : IAsyncLifetime
{
	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(20);

	private WebApplication? _app;

	private HttpClient? _client;

	private SocketsHttpHandler? _handler;

	/// <summary>Gets the scripted IOS server of the default credential domain.</summary>
	internal ScriptedSshServer DefaultServer { get; private set; } = null!;

	/// <summary>Gets the scripted IOS server of the lab credential domain.</summary>
	internal ScriptedSshServer LabServer { get; private set; } = null!;

	/// <summary>Gets the HTTP client that talks to the application over its real Kestrel socket.</summary>
	public HttpClient Client => _client ?? throw new InvalidOperationException("The fixture is not initialized.");

	/// <summary>Gets the application's services, for assertions that need to reach into the container.</summary>
	public IServiceProvider Services => _app?.Services ?? throw new InvalidOperationException("The fixture is not initialized.");

	/// <summary>Gets one entry for every request whose operation was cancelled because the HTTP request was aborted.</summary>
	public ConcurrentQueue<string> Aborts { get; } = new();

	/// <summary>Gets the address Kestrel actually bound (the port is random).</summary>
	public Uri BaseAddress { get; private set; } = null!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DeviceScenario scenario = DeviceScenarios.For(StandaloneApp.DEVICE_TYPE);
		DefaultServer = await scenario.StartServerAsync(ServerOptions(ScriptedCredentials.USER, ScriptedCredentials.PASSWORD), device => device.Outputs["show version"] = RealisticShowVersion.Lines, cancellationToken: TestContext.Current.CancellationToken);
		LabServer = await scenario.StartServerAsync(ServerOptions(ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD), device => device.Outputs["show version"] = RealisticShowVersion.Lines, cancellationToken: TestContext.Current.CancellationToken);

		_app = StandaloneApp.Build(StandaloneApp.Configuration(DefaultServer.Port, LabServer.Port), Aborts);
		using CancellationTokenSource start = TestTime.Bound(TestContext.Current.CancellationToken, TimeSpan.FromSeconds(30));
		await _app.StartAsync(start.Token);

		string address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
		BaseAddress = new Uri(address);
		_handler = new SocketsHttpHandler { UseProxy = false };
		_client = new HttpClient(_handler, disposeHandler: false) { BaseAddress = BaseAddress, Timeout = TimeSpan.FromSeconds(60) };
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_client?.Dispose();
		_handler?.Dispose();

		if (_app is not null)
		{
			try
			{
				using CancellationTokenSource stop = new(_stopTimeout);
				await _app.StopAsync(stop.Token);
			}
			catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
			{
				_ = ex;
			}

			await _app.DisposeAsync();
		}

		if (DefaultServer is not null)
		{
			await DefaultServer.DisposeAsync();
		}

		if (LabServer is not null)
		{
			await LabServer.DisposeAsync();
		}
	}

	private static ScriptedServerOptions ServerOptions(string user, string password) => new()
	{
		Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password },
		Stall = static line => line.StartsWith(StandaloneApp.StallCommand, StringComparison.Ordinal),
	};
}
