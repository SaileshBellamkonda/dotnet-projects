// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>The sample on a real Kestrel port over https. Its store is in memory, so each host starts empty.</summary>
internal sealed class DashboardHostApp : IAsyncDisposable
{
	private readonly X509Certificate2 _certificate;
	private readonly Factory _factory;
	private readonly Dictionary<string, string?> _previousVariables;

	private DashboardHostApp(X509Certificate2 certificate, Factory factory, Dictionary<string, string?> previousVariables)
	{
		_certificate = certificate;
		_factory = factory;
		_previousVariables = previousVariables;
	}

	/// <summary>Gets the address of the sample.</summary>
	public Uri BaseAddress => _factory.ClientOptions.BaseAddress;

	/// <summary>Starts the sample.</summary>
	/// <param name="renderMode">The render mode the sample is configured with.</param>
	/// <returns>The running sample.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned application owns what is created here; a failure disposes it in the catch.")]
	public static DashboardHostApp Start(UiRenderMode renderMode)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal)
		{
			// Development serves the static assets of the referenced projects and allows the sign-in without a provider.
			["ASPNETCORE_ENVIRONMENT"] = "Development",
			["Authentication__Mode"] = "Development",
			["Ui__UseFontCdn"] = "false",
			["Ui__RenderMode"] = renderMode.ToString(),
		};
		Dictionary<string, string?> previous = new(StringComparer.Ordinal);
		X509Certificate2? certificate = null;
		Factory? factory = null;

		try
		{
			foreach ((string name, string value) in variables)
			{
				previous[name] = Environment.GetEnvironmentVariable(name);
				Environment.SetEnvironmentVariable(name, value);
			}

			certificate = TestCertificate.CreateForLoopback();
			X509Certificate2 served = certificate;
			factory = new Factory();
			factory.UseKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(served)));
			factory.StartServer();

			return new DashboardHostApp(certificate, factory, previous);
		}
		catch
		{
			factory?.Dispose();
			certificate?.Dispose();
			Restore(previous);
			throw;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _factory.DisposeAsync().ConfigureAwait(false);
		Restore(_previousVariables);
		_certificate.Dispose();
	}

	private static void Restore(Dictionary<string, string?> previous)
	{
		foreach ((string name, string? value) in previous)
		{
			Environment.SetEnvironmentVariable(name, value);
		}
	}

	private sealed class Factory : WebApplicationFactory<Program>
	{
		protected override void ConfigureWebHost(IWebHostBuilder builder)
		{
			ArgumentNullException.ThrowIfNull(builder);

			// Qualified: Selenium has a LogLevel of its own.
			builder.ConfigureLogging(static logging => logging.AddFilter("Microsoft", Microsoft.Extensions.Logging.LogLevel.Warning));
		}
	}
}
