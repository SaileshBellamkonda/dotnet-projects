// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.TestIdentityProvider;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// A fake-backed API and the host in the WebAssembly render mode, both on real Kestrel ports, with the user signed in by
/// the shell's <c>Development</c> mode.
/// </summary>
internal sealed class WasmWorkflowHost : IDisposable
{
	private readonly WorkflowApiFactory _api;
	private readonly WorkflowServerFactory _server;
	private readonly FrontProxy? _proxy;

	private WasmWorkflowHost(WorkflowApiFactory api, WorkflowServerFactory server, Uri apiBaseAddress, FrontProxy? proxy)
	{
		_api = api;
		_server = server;
		_proxy = proxy;
		ApiBaseAddress = apiBaseAddress;
	}

	/// <summary>Gets the address a browser opens: the host, or the proxy in front of it.</summary>
	public Uri BaseAddress => _proxy?.BaseAddress ?? _server.ClientOptions.BaseAddress;

	/// <summary>Gets the address of the API the host calls.</summary>
	public Uri ApiBaseAddress { get; }

	/// <summary>Starts the API and the host.</summary>
	/// <param name="store">The store behind the API.</param>
	/// <param name="client">The client behind the API.</param>
	/// <param name="onApiStarted">A callback that receives the API factory once the API listens, before the host starts; it lets a test watch the API it started.</param>
	/// <param name="extraHubs">Further hubs the API serves beside <c>default</c>, each with its own fakes, or <see langword="null"/> for none. The API is unsecured, so a user sees every hub.</param>
	/// <param name="stripPrefix">
	/// The path prefix, such as <c>/app001</c>, of a <see cref="FrontProxy"/> that stands in front of the host and strips it, or
	/// <see langword="null"/> for no proxy. <see cref="BaseAddress"/> is then the proxy's.
	/// </param>
	/// <returns>The running pair.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned host owns what is created here.")]
	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "The proxy awaits with ConfigureAwait(false), so a test that blocks on it cannot deadlock.")]
	public static WasmWorkflowHost Start(FakeWorkflowStore store, FakeWorkflowClient client, Action<WorkflowApiFactory>? onApiStarted = null, IReadOnlyList<WorkflowApiExtraHub>? extraHubs = null, string? stripPrefix = null)
	{
		WorkflowApiFactory api = new(WorkflowApiFactory.WithTaskHubs(WorkflowApiFactory.UnsecuredSettings(), [.. (extraHubs ?? []).Select(static hub => hub.Name)]));
		WorkflowServerFactory? server = null;

		try
		{
			Uri apiBaseAddress = api.StartOnRealKestrelServer(store, client, extraHubs: extraHubs);
			onApiStarted?.Invoke(api);

			server = new WorkflowServerFactory(workflowApiBaseAddress: apiBaseAddress, renderMode: UiRenderMode.WebAssembly);
			server.UseKestrel(0);
			server.StartServer();

			FrontProxy? proxy = stripPrefix is null
				? null
				: FrontProxy.StartAsync(server.ClientOptions.BaseAddress, stripPrefix, FrontProxyMode.StripPrefix).GetAwaiter().GetResult();

			return new WasmWorkflowHost(api, server, apiBaseAddress, proxy);
		}
		catch
		{
			// What a start that failed began is stopped, and the variables it set are removed, before the failure goes on.
			server?.Dispose();
			api.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "The framework's disposal awaits with ConfigureAwait(false), so a test that blocks on it cannot deadlock.")]
	public void Dispose()
	{
		_proxy?.DisposeAsync().AsTask().GetAwaiter().GetResult();
		_server.Dispose();
		_api.Dispose();
	}
}
