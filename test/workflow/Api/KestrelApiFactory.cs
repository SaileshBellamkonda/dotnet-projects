// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Hosts the API, with every plane mapped, on a real Kestrel socket over a chosen HTTP version, and records what each
/// request looked like when it reached the server.
/// </summary>
/// <remarks>
/// <para>
/// <strong>For the tests of anything that depends on the raw request target.</strong> The in-memory test server never sets
/// <see cref="IHttpRequestFeature.RawTarget"/>, so a test of an encoded slash that runs on it passes without exercising
/// the code under test. A test on this host asserts <see cref="Requests"/> to prove the raw target was there.
/// </para>
/// <para>
/// Configuration arrives as environment variables for the reason <see cref="WorkflowApiFactory"/> gives, so tests
/// using this host run serially in <see cref="WorkflowApiCollection"/>.
/// </para>
/// </remarks>
internal sealed class KestrelApiFactory : WebApplicationFactory<Program>
{
	private readonly List<(string Name, string? Previous)> _variables = [];
	private readonly List<(string Protocol, string RawTarget)> _requests = [];
	private readonly IdRecordingWorkflowStore _store;
	private readonly FakeWorkflowClient _client;
	private readonly HttpProtocols _protocols;
	private readonly string? _pathBase;

	/// <summary>Initializes a host that serves the given store and client.</summary>
	/// <param name="store">The store of the <c>default</c> task hub.</param>
	/// <param name="client">The workflow client of the <c>default</c> task hub.</param>
	/// <param name="protocols">The HTTP versions the socket speaks.</param>
	/// <param name="pathBase">A path base the host serves below, such as <c>/gateway</c>, or <see langword="null"/> for none.</param>
	public KestrelApiFactory(IdRecordingWorkflowStore store, FakeWorkflowClient client, HttpProtocols protocols, string? pathBase = null)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentNullException.ThrowIfNull(client);

		_store = store;
		_client = client;
		_protocols = protocols;
		_pathBase = pathBase;

		Set("ASPNETCORE_ENVIRONMENT", "Development");
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		foreach ((string key, string? value) in settings)
		{
			Set(key.Replace(":", "__", StringComparison.Ordinal), value);
		}
	}

	/// <summary>Gets the protocol and the raw request target of every request that reached the server.</summary>
	public IReadOnlyList<(string Protocol, string RawTarget)> Requests
	{
		get
		{
			lock (_requests)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>Forgets the requests seen so far.</summary>
	public void ClearRequests()
	{
		lock (_requests)
		{
			_requests.Clear();
		}
	}

	/// <summary>Starts the host on a free local port.</summary>
	/// <returns>The address the host listens on, below which <see cref="HttpClient"/> may add the path base.</returns>
	public Uri Start()
	{
		UseKestrel(0);
		StartServer();
		return ClientOptions.BaseAddress;
	}

	/// <inheritdoc/>
	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.ConfigureLogging(logging => logging.AddFilter("Microsoft", LogLevel.Warning).AddFilter("System", LogLevel.Warning));
		builder.ConfigureKestrel(kestrel => kestrel.ConfigureEndpointDefaults(endpoint => endpoint.Protocols = _protocols));
		builder.ConfigureTestServices(services =>
		{
			services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => _store);
			services.AddKeyedSingleton<IWorkflowClient>("default", (_, _) => _client);
			services.AddSingleton<IStartupFilter>(new ObserverStartupFilter(_requests, _pathBase));
		});
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		// The host stops first, while the variables still hold what it was configured with.
		base.Dispose(disposing);

		if (disposing)
		{
			// Newest first, so that a variable set twice ends with the value it had before the first time.
			for (int index = _variables.Count - 1; index >= 0; index--)
			{
				Environment.SetEnvironmentVariable(_variables[index].Name, _variables[index].Previous);
			}

			_variables.Clear();
		}
	}

	private void Set(string variable, string? value)
	{
		_variables.Add((variable, Environment.GetEnvironmentVariable(variable)));
		Environment.SetEnvironmentVariable(variable, value);
	}

	/// <summary>Serves below a path base and records each request ahead of the rest of the pipeline.</summary>
	private sealed class ObserverStartupFilter(List<(string Protocol, string RawTarget)> requests, string? pathBase) : IStartupFilter
	{
		public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
		{
			ArgumentNullException.ThrowIfNull(next);

			return app =>
			{
				if (pathBase is not null)
				{
					app.UsePathBase(pathBase);
				}

				app.Use((context, following) =>
				{
					lock (requests)
					{
						requests.Add((context.Request.Protocol, context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? string.Empty));
					}

					return following();
				});

				next(app);
			};
		}
	}
}
